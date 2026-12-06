namespace DebugContextBuilder.Core;

/// <summary>
/// One Windows Event Viewer entry, as read from the Application or System log.
/// A plain data record so the formatting logic (<see cref="EventLogFormatter"/>) stays
/// pure and testable without touching the real event log.
/// </summary>
public sealed record EventLogEntry
{
    /// <summary>When the event was written (local time).</summary>
    public required DateTimeOffset TimeCreated { get; init; }

    /// <summary>Source log name, e.g. "Application" or "System".</summary>
    public required string LogName { get; init; }

    /// <summary>Event ID (e.g. 1000 for an application crash).</summary>
    public required int Id { get; init; }

    /// <summary>"Error" or "Warning" — the only levels this app collects (AGENTS.md MVP scope).</summary>
    public required string Level { get; init; }

    /// <summary>Source/provider name, e.g. "Application Error".</summary>
    public required string ProviderName { get; init; }

    /// <summary>Fully formatted event message (may be long; the formatter caps it).</summary>
    public required string Message { get; init; }

    /// <summary>
    /// How many identical events were collapsed into this one by deduplication
    /// (1 = unique). Set by <see cref="EventLogFormatter.Deduplicate"/>.
    /// </summary>
    public int RepeatCount { get; init; } = 1;
}