using System.Text.Json;
using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

/// <summary>
/// Tests for the step-9 pure logic: SSE chunk parsing (including llama.cpp's
/// reasoning_content split) and the chat-request JSON builder.
/// </summary>
public class LlmClientLogicTests
{
    // ---- LlmStreamParser.ParseLine ---------------------------------------------------------

    [Fact]
    public void ParseLine_ContentChunk_ReturnsContent()
    {
        var line = """data: {"choices":[{"delta":{"content":"Hello"},"index":0}]}""";

        var delta = LlmStreamParser.ParseLine(line);

        Assert.NotNull(delta);
        Assert.Equal("Hello", delta!.Content);
        Assert.Null(delta.ReasoningContent);
        Assert.False(delta.Done);
    }

    [Fact]
    public void ParseLine_ReasoningChunk_ReturnsReasoningSeparately()
    {
        var line = """data: {"choices":[{"delta":{"reasoning_content":"Let me think…"}}]}""";

        var delta = LlmStreamParser.ParseLine(line);

        Assert.NotNull(delta);
        Assert.Null(delta!.Content);
        Assert.Equal("Let me think…", delta.ReasoningContent);
    }

    [Fact]
    public void ParseLine_BothFields_ReturnsBoth()
    {
        var line = """data: {"choices":[{"delta":{"content":"A","reasoning_content":"R"}}]}""";

        var delta = LlmStreamParser.ParseLine(line);

        Assert.Equal("A", delta!.Content);
        Assert.Equal("R", delta.ReasoningContent);
    }

    [Fact]
    public void ParseLine_DoneSentinel_MarksDone()
    {
        var delta = LlmStreamParser.ParseLine("data: [DONE]");

        Assert.NotNull(delta);
        Assert.True(delta!.Done);
        Assert.Null(delta.Content);
        Assert.Null(delta.ReasoningContent);
    }

    [Fact]
    public void ParseLine_RoleOnlyChunk_ReturnsNull()
    {
        // The first chunk often carries only {"role":"assistant"} — no text yet.
        var line = """data: {"choices":[{"delta":{"role":"assistant"}}]}""";

        Assert.Null(LlmStreamParser.ParseLine(line));
    }

    [Theory]
    [InlineData("")]                       // blank line between events
    [InlineData("   ")]                    // whitespace
    [InlineData(": keep-alive")]           // SSE comment
    [InlineData("event: message")]         // non-data field
    [InlineData("id: 42")]                 // non-data field
    [InlineData("data:")]                  // empty data payload
    [InlineData("data: not json at all")]  // malformed payload
    [InlineData("""data: {"no_choices":true}""")] // unexpected shape
    [InlineData("""data: {"choices":[]}""")]       // empty choices
    [InlineData("""data: [truncated""")]   // truncated JSON mid-stream
    public void ParseLine_NonContentLine_ReturnsNull(string line)
    {
        Assert.Null(LlmStreamParser.ParseLine(line));
    }

    [Fact]
    public void ParseLine_CrlfLineEnding_StillParses()
    {
        var line = "data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\r\n";

        var delta = LlmStreamParser.ParseLine(line);

        Assert.Equal("ok", delta!.Content);
    }

    [Fact]
    public void ParseLine_NullContentValue_TreatedAsNoContent()
    {
        // Some servers send "content": null on the final chunk.
        var line = """data: {"choices":[{"delta":{"content":null,"finish_reason":"stop"}}]}""";

        Assert.Null(LlmStreamParser.ParseLine(line));
    }

    // ---- LlmRequestBuilder ------------------------------------------------------------------

    [Fact]
    public void BuildChatRequestJson_ContainsModelMessagesAndStream()
    {
        var messages = new[]
        {
            new ChatMessage(ChatRole.User, "First line\nsecond \"quoted\" line"),
            new ChatMessage(ChatRole.Assistant, "Answer"),
            new ChatMessage(ChatRole.User, "Follow-up?"),
        };

        var json = LlmRequestBuilder.BuildChatRequestJson(messages, "qwen4-35b-a3b");

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("qwen4-35b-a3b", root.GetProperty("model").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());

        var msgs = root.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(3, msgs.Count);
        Assert.Equal("user", msgs[0].GetProperty("role").GetString());
        Assert.Equal("First line\nsecond \"quoted\" line", msgs[0].GetProperty("content").GetString());
        Assert.Equal("assistant", msgs[1].GetProperty("role").GetString());
        Assert.Equal("user", msgs[2].GetProperty("role").GetString());
    }

    [Fact]
    public void BuildChatRequestJson_EmptyMessages_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => LlmRequestBuilder.BuildChatRequestJson(Array.Empty<ChatMessage>(), "m"));
    }

    [Fact]
    public void BuildChatRequestJson_EmptyModel_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            LlmRequestBuilder.BuildChatRequestJson(
                new[] { new ChatMessage(ChatRole.User, "hi") }, "  "));
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080/v1", "http://127.0.0.1:8080/v1/chat/completions")]
    [InlineData("http://127.0.0.1:8080/v1/", "http://127.0.0.1:8080/v1/chat/completions")]
    [InlineData("http://127.0.0.1:8080/", "http://127.0.0.1:8080/chat/completions")]
    [InlineData("http://127.0.0.1:8080", "http://127.0.0.1:8080/chat/completions")]
    public void BuildEndpointUrl_JoinsCleanly(string baseUrl, string expected)
    {
        Assert.Equal(expected, LlmRequestBuilder.BuildEndpointUrl(baseUrl));
    }

    [Fact]
    public void BuildEndpointUrl_CustomEndpoint_JoinsCleanly()
    {
        Assert.Equal(
            "http://host:1234/v1/completions",
            LlmRequestBuilder.BuildEndpointUrl("http://host:1234/v1/", "/completions"));
    }

    // ---- ChatMessage ------------------------------------------------------------------------

    [Theory]
    [InlineData(ChatRole.System, "system")]
    [InlineData(ChatRole.User, "user")]
    [InlineData(ChatRole.Assistant, "assistant")]
    public void ChatMessage_RoleName_MatchesApiVocabulary(ChatRole role, string expected)
    {
        Assert.Equal(expected, new ChatMessage(role, "x").RoleName);
    }
}