using System.Text;

namespace DebugContextBuilder.Core;

/// <summary>
/// Diagnostics from <see cref="EventLogFormatter.FormatSection"/>, so the UI can tell the
/// user what happened without re-parsing the section string.
/// </summary>
public sealed class EventSectionResult
{
    /// <summary>The markdown block to insert into the prompt (always non-empty).</summary>
    public string Section { get; init; } = string.Empty;

    /// <summary>Entries actually listed (deduplicated, capped, within the char budget).</summary>
    public int EntriesIncluded { get; init; }

    /// <summary>Unique entries after deduplication (before the entry cap / char budget).</summary>
    public int EntriesAfterDedupe { get; init; }

    /// <summary>Entries as read from the logs, before deduplication.</summary>
    public int RawCount { get; init; }

    /// <summary>True when some unique entries were omitted (entry cap or char budget).</summary>
    public bool WasTruncated { get; init; }
}

/// <summary>
/// Pure logic for turning raw <see cref="EventLogEntry"/> lists into the "Recent Windows
/// events" prompt section: deduplication, ordering, per-entry message caps, an overall entry
/// cap, and a character budget with a visible note about what was omitted (AGENTS.md: "show
/// the user what was truncated"). No Win32, no event-log access — the app's
/// <c>EventLogService</c> does the reading and hands the results in here.
/// </summary>
public static class EventLogFormatter
{
    /// <summary>Hard cap on listed entries, so a noisy window can never bloat the prompt.</summary>
    public const int MaxEntries = 20;

    /// <summary>Per-entry message cap (whitespace-collapsed characters before the "…").</summary>
    public const int MaxMessageChars = 300;

    /// <summary>
    /// Deduplication compares the first N whitespace-normalized characters of the message:
    /// Windows often appends varying details (timestamps, PIDs) to otherwise identical errors.
    /// </summary>
    private const int DedupePrefixChars = 200;

    /// <summary>
    /// Collapses entries that share log, provider, event ID and message prefix, keeping the
    /// most recent occurrence of each and recording how many were collapsed
    /// (<see cref="EventLogEntry.RepeatCount"/>). Result is ordered newest first.
    /// </summary>
    public static IReadOnlyList<EventLogEntry> Deduplicate(IEnumerable<EventLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var kept = new Dictionary<string, EventLogEntry>();
        var counts = new Dictionary<string, int>();

        foreach (var entry in entries)
        {
            var key = DedupeKey(entry);
            counts[key] = counts.GetValueOrDefault(key) + 1;
            if (!kept.TryGetValue(key, out var current) || entry.TimeCreated > current.TimeCreated)
            {
                kept[key] = entry;
            }
        }

        return kept
            .Select(pair => counts[pair.Key] > 1
                ? pair.Value with { RepeatCount = counts[pair.Key] }
                : pair.Value)
            .OrderByDescending(e => e.TimeCreated)
            .ToList();
    }

    /// <summary>
    /// Builds the "## Recent Windows events" section. The header is always present; entry
    /// lines are added while they fit within <paramref name="maxChars"/> (the header itself
    /// is not counted against the budget, matching how the error-text section behaves).
    /// An empty input list still produces a section that explicitly says no events were
    /// found — that is useful context for the model ("we checked, there was nothing").
    /// </summary>
    public static EventSectionResult FormatSection(
        IReadOnlyList<EventLogEntry> entries,
        int maxChars,
        string windowDescription = "last 30 minutes")
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (maxChars < 1)
        {
            maxChars = 1;
        }

        var rawCount = entries.Count;
        var header =
            $"## Recent Windows events\n{Capitalize(windowDescription)}, Application + System logs, " +
            "Error and Warning level, deduplicated:";

        if (rawCount == 0)
        {
            return new EventSectionResult
            {
                Section = header + " no events found.",
                RawCount = 0,
                EntriesAfterDedupe = 0,
                EntriesIncluded = 0,
            };
        }

        var groups = Deduplicate(entries);
        var sb = new StringBuilder();
        sb.Append(header);
        var summary = groups.Count < rawCount
            ? $"{rawCount} raw {(rawCount == 1 ? "entry" : "entries")} -> {groups.Count} unique"
            : $"{groups.Count} {(groups.Count == 1 ? "entry" : "entries")}";
        sb.Append(' ').Append(summary).Append(".\n");

        var included = 0;
        var omitted = 0;
        foreach (var entry in groups)
        {
            if (included >= MaxEntries)
            {
                omitted = groups.Count - included;
                break;
            }

            var line = FormatLine(entry);
            if (sb.Length + line.Length + 1 > maxChars)
            {
                omitted = groups.Count - included;
                break;
            }

            sb.Append(line).Append('\n');
            included++;
        }

        if (omitted > 0)
        {
            sb.Append($"\n[… {omitted} more event(s) omitted …]");
        }

        return new EventSectionResult
        {
            Section = sb.ToString(),
            RawCount = rawCount,
            EntriesAfterDedupe = groups.Count,
            EntriesIncluded = included,
            WasTruncated = omitted > 0,
        };
    }

    private static string FormatLine(EventLogEntry entry)
    {
        var time = entry.TimeCreated.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
        var message = NormalizeWhitespace(entry.Message);
        if (message.Length > MaxMessageChars)
        {
            message = message[..MaxMessageChars] + "…";
        }
        else if (message.Length == 0)
        {
            message = "(no message)";
        }

        var repeat = entry.RepeatCount > 1 ? $" | {entry.RepeatCount}x" : string.Empty;
        return $"- [{time}] {entry.LogName} | {entry.Level} | ID {entry.Id} | {entry.ProviderName}{repeat}: {message}";
    }

    private static string DedupeKey(EventLogEntry entry)
    {
        var prefix = NormalizeWhitespace(entry.Message);
        if (prefix.Length > DedupePrefixChars)
        {
            prefix = prefix[..DedupePrefixChars];
        }

        return string.Join('|', entry.LogName, entry.ProviderName, entry.Id, prefix);
    }

    /// <summary>Collapse all whitespace runs to single spaces and trim (messages are often multi-line).</summary>
    internal static string NormalizeWhitespace(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(message.Length);
        var pendingSpace = false;
        foreach (var ch in message)
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = sb.Length > 0;
            }
            else
            {
                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }

                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static string Capitalize(string value) =>
        string.IsNullOrEmpty(value) ? value : char.ToUpperInvariant(value[0]) + value[1..];
}