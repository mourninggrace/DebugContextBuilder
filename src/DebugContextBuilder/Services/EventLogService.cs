using System.Diagnostics.Eventing.Reader;
using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// Reads recent Error/Warning entries from the Application and System event logs
/// (AGENTS.md MVP scope: last 30 minutes, deduplicated by Core's EventLogFormatter).
/// Purely local via <c>System.Diagnostics.Eventing.Reader</c> — no network.
///
/// Failure policy: this runs inside the capture flow, so it must never throw and never
/// block the UI for long. Each log is read in its own try/catch (a disabled or inaccessible
/// log degrades to "no entries" with a warning in the log), and a per-log record cap keeps
/// a noisy window bounded. Callers should invoke <see cref="GetRecentEvents"/> on a
/// background thread (Task.Run) from the UI.
/// </summary>
public static class EventLogService
{
    /// <summary>
    /// How far back to look. Keep in sync with the formatter's default window text
    /// ("last 30 minutes") — both describe the same MVP scope from AGENTS.md.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    private static readonly string[] LogNames = ["Application", "System"];

    /// <summary>Safety cap per log so a noisy 30-minute window can't stall the capture flow.</summary>
    private const int MaxRecordsPerLog = 500;

    public static IReadOnlyList<EventLogEntry> GetRecentEvents()
    {
        var entries = new List<EventLogEntry>();
        foreach (var logName in LogNames)
        {
            try
            {
                entries.AddRange(ReadLog(logName));
            }
            catch (Exception ex)
            {
                // e.g. log disabled, inaccessible, or query syntax rejected — degrade gracefully.
                AppLogger.Warn($"Could not read the '{logName}' event log: {ex.Message}");
            }
        }

        AppLogger.Info(
            $"Event log scan ({Window.TotalMinutes:F0} min, Application + System, Error/Warning): " +
            $"{entries.Count} raw entries.");
        return entries;
    }

    private static IEnumerable<EventLogEntry> ReadLog(string logName)
    {
        // Level 2 = Error, Level 3 = Warning (AGENTS.md MVP scope — Critical is excluded on
        // purpose; the spec says Error/Warning). timediff(@SystemTime) is in milliseconds.
        var maxAgeMs = (long)Window.TotalMilliseconds;
        var query = new EventLogQuery(
            logName,
            PathType.LogName,
            $"*[System[(Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= {maxAgeMs}]]]");

        var results = new List<EventLogEntry>();
        using var reader = new EventLogReader(query);
        for (EventRecord? record; (record = reader.ReadEvent()) is not null;)
        {
            using (record)
            {
                if (results.Count >= MaxRecordsPerLog)
                {
                    AppLogger.Warn(
                        $"'{logName}' hit the {MaxRecordsPerLog}-entry scan cap; " +
                        "the rest of the window was skipped.");
                    break;
                }

                string? message;
                try
                {
                    // NOTE: the managed API is FormatDescription — "FormatMessage" is the
                    // Win32 name and is not exposed on EventRecord (verified by reflection
                    // against System.Diagnostics.EventLog 11.0.0, all TFMs).
                    message = record.FormatDescription();
                }
                catch (Exception ex)
                {
                    // A message resource can fail to format; keep the entry, note the problem.
                    AppLogger.Warn($"Could not format event {record.Id} in '{logName}': {ex.Message}");
                    message = "(message could not be formatted)";
                }

                results.Add(new EventLogEntry
                {
                    TimeCreated = record.TimeCreated ?? DateTimeOffset.Now,
                    LogName = logName,
                    Id = record.Id,
                    // The query only returns levels 2 and 3.
                    Level = record.Level == 3 ? "Warning" : "Error",
                    ProviderName = string.IsNullOrWhiteSpace(record.ProviderName)
                        ? "(unknown provider)"
                        : record.ProviderName,
                    Message = string.IsNullOrWhiteSpace(message) ? "(no message)" : message,
                });
            }
        }

        return results;
    }
}