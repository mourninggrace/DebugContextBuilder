using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// Step 9: streaming client for the local llama.cpp server (OpenAI-compatible
/// POST /chat/completions). Plain HttpClient + System.Text.Json — no SDKs. One request at a
/// time (the caller enforces that); never touches the UI thread. Designed for a SLOW model
/// (AGENTS.md): 15-minute timeout, cooperative cancellation, and a per-delta callback so the
/// UI can show text (and reasoning) as it arrives.
/// </summary>
internal static class LlmClient
{
    /// <summary>AGENTS.md: request timeout is 15 minutes (reasoning models can be slow).</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(15);

    private static readonly HttpClient s_http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            // The per-request CancellationTokenSource enforces the 15-minute budget; the
            // HttpClient timeout itself must not fire first with a different exception type.
            Timeout = Timeout.InfiniteTimeSpan,
        };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    /// <summary>
    /// Streams a chat completion. <paramref name="onDelta"/> is invoked on the calling
    /// (background) thread for every parsed chunk; both reasoning and answer text are delivered
    /// separately so the UI can split them. Throws <see cref="LlmServerUnavailableException"/>
    /// with a human-readable message when the server cannot be reached or answers with an error
    /// status; throws <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    public static async Task StreamChatAsync(
        IReadOnlyList<ChatMessage> messages,
        string baseUrl,
        string model,
        Action<LlmStreamParser.Delta> onDelta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(onDelta);

        var url = LlmRequestBuilder.BuildEndpointUrl(baseUrl);
        var json = LlmRequestBuilder.BuildChatRequestJson(messages, model);

        using var timeoutCts = new CancellationTokenSource(RequestTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        AppLogger.Info($"LLM request -> {url} (model={model}, {messages.Count} message(s), {json.Length} char body).");
        var started = Stopwatch.StartNew();

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        HttpResponseMessage response;
        try
        {
            response = await s_http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
        }
        catch (OperationCanceledException ex)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw; // user pressed Cancel
            }

            throw new LlmServerUnavailableException(
                $"The request timed out after {RequestTimeout.TotalMinutes:0} minutes.", ex);
        }
        catch (Exception ex) // HttpRequestException (connection refused etc.)
        {
            throw new LlmServerUnavailableException(
                $"Could not reach the local LLM server at {baseUrl}. " +
                "Is llama-server running? You can still use \"Copy prompt\" and paste it anywhere.",
                ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var body = await SafeReadBodyAsync(response, linked.Token);
                throw new LlmServerUnavailableException(
                    $"The LLM server answered with HTTP {(int)response.StatusCode}. " +
                    $"{Truncate(body, 400)}",
                    inner: null);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            string? line;
            while ((line = await reader.ReadLineAsync(linked.Token)) is not null)
            {
                var delta = LlmStreamParser.ParseLine(line);
                if (delta is not null)
                {
                    onDelta(delta);
                }

                if (delta?.Done == true)
                {
                    break;
                }
            }
        }

        AppLogger.Info($"LLM stream finished in {started.Elapsed.TotalSeconds:F1}s.");
    }

    private static async Task<string> SafeReadBodyAsync(HttpResponseMessage response, CancellationToken token)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(token);
            return Truncate(body, 400);
        }
        catch
        {
            return "(no error body)";
        }
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";
}

/// <summary>Thrown when the local LLM server cannot be reached or returns an error status.</summary>
public sealed class LlmServerUnavailableException : Exception
{
    public LlmServerUnavailableException(string message, Exception? inner)
        : base(message, inner)
    {
    }
}