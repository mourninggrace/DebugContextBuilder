namespace DebugContextBuilder.Core;

/// <summary>
/// A saved chat conversation (step 10). <c>Id</c> is 0 until the session has been saved at
/// least once (<see cref="HistoryStore.SaveSession"/> returns the stored copy with its id).
/// Messages keep the full conversation including assistant reasoning, so a reopened session
/// looks exactly like the live one.
/// </summary>
public sealed class ChatSession
{
    /// <summary>Database id. 0 means "not saved yet".</summary>
    public long Id { get; init; }

    /// <summary>Short title shown in the history list (see <see cref="SessionTitle"/>).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>UTC instant the session was first saved.</summary>
    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;

    /// <summary>UTC instant of the last save.</summary>
    public DateTime UpdatedUtc { get; init; } = DateTime.UtcNow;

    /// <summary>The model name used for this conversation (informational).</summary>
    public string Model { get; init; } = string.Empty;

    /// <summary>The conversation, oldest first.</summary>
    public IReadOnlyList<ChatMessage> Messages { get; init; } = [];
}

/// <summary>One row of the history list: everything except the messages themselves.</summary>
/// <param name="Id">Database id.</param>
/// <param name="Title">Session title.</param>
/// <param name="CreatedUtc">UTC instant the session was first saved.</param>
/// <param name="UpdatedUtc">UTC instant of the last save.</param>
/// <param name="Model">Model name used.</param>
/// <param name="MessageCount">Number of messages in the session.</param>
public sealed record ChatSessionSummary(
    long Id,
    string Title,
    DateTime CreatedUtc,
    DateTime UpdatedUtc,
    string Model,
    int MessageCount);