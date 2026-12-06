using System.Text;
using System.Text.Json;

namespace DebugContextBuilder.Core;

/// <summary>
/// Builds the JSON body for POST /chat/completions (OpenAI-compatible, as served by
/// llama.cpp). Plain System.Text.Json — deliberately no OpenAI/Anthropic SDK (AGENTS.md hard
/// requirement). Also provides the response-URL joiner so "http://host:port/v1" +
/// "chat/completions" behaves predictably.
/// </summary>
public static class LlmRequestBuilder
{
    /// <summary>
    /// Serializes the chat request. Includes only the fields llama.cpp needs: model, messages,
    /// stream, temperature. Reasoning is enabled by the model/server defaults — we do not send
    /// chat_template_kwargs, so the server's own settings decide.
    /// </summary>
    public static string BuildChatRequestJson(
        IReadOnlyList<ChatMessage> messages,
        string model,
        bool stream = true,
        double temperature = 0.2)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Count == 0)
        {
            throw new ArgumentException("At least one message is required.", nameof(messages));
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new ArgumentException("Model name is required.", nameof(model));
        }

        using var streamBuffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(streamBuffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model", model);
            writer.WriteBoolean("stream", stream);
            writer.WriteNumber("temperature", temperature);
            writer.WriteStartArray("messages");
            foreach (var message in messages)
            {
                writer.WriteStartObject();
                writer.WriteString("role", message.RoleName);
                writer.WriteString("content", message.Content);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(streamBuffer.ToArray());
    }

    /// <summary>
    /// Joins a base URL (settings, e.g. "http://127.0.0.1:8080/v1") with the endpoint path
    /// ("chat/completions"). Trims stray slashes on both sides so "http://host:8080/v1/" and
    /// "http://host:8080/v1" both yield the same URL. No "//" is produced between segments.
    /// </summary>
    public static string BuildEndpointUrl(string baseUrl, string endpointPath = "chat/completions")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointPath);

        var trimmedBase = baseUrl.Trim().TrimEnd('/');
        var endpoint = endpointPath.Trim().TrimStart('/');

        // If the base already ends with /vN (the OpenAI convention), don't double it.
        return $"{trimmedBase}/{endpoint}";
    }
}