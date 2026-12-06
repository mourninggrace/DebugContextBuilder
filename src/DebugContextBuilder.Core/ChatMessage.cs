namespace DebugContextBuilder.Core;

/// <summary>Roles for the OpenAI-compatible chat API.</summary>
public enum ChatRole
{
    System,
    User,
    Assistant,
}

/// <summary>One message in a chat conversation.</summary>
public sealed record ChatMessage(ChatRole Role, string Content, string? Reasoning = null)
{
    /// <summary>The role name used on the wire ("system" / "user" / "assistant").</summary>
    public string RoleName => Role switch
    {
        ChatRole.System => "system",
        ChatRole.User => "user",
        ChatRole.Assistant => "assistant",
        _ => "user",
    };
}