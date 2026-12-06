using System.Text.Json;

namespace DebugContextBuilder.Core;

/// <summary>
/// Pure parser for one SSE line from the OpenAI-compatible streaming endpoint
/// (AGENTS.md step 9). A chunk line looks like <c>data: {"choices":[{"delta":{...}}]}</c> and
/// the stream ends with <c>data: [DONE]</c>. llama.cpp sends the model's reasoning in a
/// separate <c>reasoning_content</c> field; we surface both.
/// </summary>
public static class LlmStreamParser
{
    /// <summary>A parsed streaming delta. At least one field is usually non-null; Done=true
    /// marks the final sentinel.</summary>
    public sealed record Delta(string? Content, string? ReasoningContent, bool Done);

    /// <summary>
    /// Parses one raw line. Returns null for lines that carry no content (blank lines, SSE
    /// comments, heartbeat events, malformed JSON) — the caller should just skip them. Never
    /// throws on malformed input: a broken chunk must not kill a long-running stream.
    /// </summary>
    public static Delta? ParseLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var text = line.TrimEnd('\r');
        if (text.StartsWith(':')) // SSE comment / keep-alive
        {
            return null;
        }

        if (!text.StartsWith("data:", StringComparison.Ordinal))
        {
            return null; // event:/id:/retry: lines are ignored
        }

        var payload = text["data:".Length..].Trim();
        if (payload.Length == 0)
        {
            return null;
        }

        if (payload == "[DONE]")
        {
            return new Delta(null, null, Done: true);
        }

        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
            {
                return null;
            }

            var first = choices[0];
            if (first.ValueKind != JsonValueKind.Object ||
                !first.TryGetProperty("delta", out var delta))
            {
                return null;
            }

            string? content = GetOptionalString(delta, "content");
            string? reasoning = GetOptionalString(delta, "reasoning_content");

            if (content is null && reasoning is null)
            {
                return null; // e.g. role-only first chunk
            }

            return new Delta(content, reasoning, Done: false);
        }
        catch (JsonException)
        {
            return null; // malformed chunk: skip, keep streaming
        }
    }

    private static string? GetOptionalString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}