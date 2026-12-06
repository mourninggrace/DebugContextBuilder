using System.Text;

namespace DebugContextBuilder.Core;

/// <summary>
/// Diagnostics from building a prompt, so the UI can tell the user what happened
/// (e.g. "error text was truncated") without re-parsing the prompt string.
/// </summary>
public sealed class PromptBuildResult
{
    /// <summary>The final prompt text — this is what gets copied or sent to the LLM.</summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>True when the captured error text exceeded the limit and was cut.</summary>
    public bool WasTruncated { get; init; }

    /// <summary>Length of the original (untouched) error text.</summary>
    public int OriginalLength { get; init; }

    /// <summary>How many characters of error text were kept (excluding the truncation note).</summary>
    public int IncludedLength { get; init; }

    /// <summary>
    /// Deduplicated event entries included in the prompt's "Recent Windows events" section
    /// (0 when no events section was built, or when none were found).
    /// </summary>
    public int EventCount { get; init; }

    /// <summary>True when the events section hit its cap/budget and entries were omitted.</summary>
    public bool EventsWasTruncated { get; init; }

    /// <summary>
    /// True when the "Active VS Code file" section hit its character budget and lines were
    /// omitted (false when no code section was built at all).
    /// </summary>
    public bool CodeWasTruncated { get; init; }

    /// <summary>
    /// True when the "System information" section hit its character budget and lines were
    /// omitted (false when no system-info section was built at all).
    /// </summary>
    public bool SystemInfoWasTruncated { get; init; }
}

/// <summary>
/// Builds the structured debugging prompt from a parsed error. Pure logic, no I/O, no WPF.
///
/// The prompt is self-contained (instruction + structured summary + error text + closing
/// question) so that copying it and pasting it into any chat works without the app. It keeps
/// the captured error text within <c>maxErrorChars</c> and states plainly in the prompt when
/// anything was truncated (AGENTS.md: "show the user what was truncated").
/// </summary>
public static class PromptBuilder
{
    /// <summary>
    /// Instruction prepended to every prompt. Reflects the app's prompt-only nature: the model
    /// explains and gives steps; it never claims to have run or applied anything.
    /// </summary>
    public static string Instruction { get; } =
        "You are a senior software engineer helping to debug an error. Explain the most likely " +
        "cause and give concrete, step-by-step instructions to fix it. Do not assume you can run, " +
        "execute, or apply anything — the user will do that themselves.";

    /// <summary>Parse raw error text and build a prompt from it in one call.</summary>
    public static PromptBuildResult BuildFromText(
        string? rawText,
        int maxErrorChars,
        IReadOnlyList<EventLogEntry>? recentEvents = null,
        CodeContextSection? codeContext = null,
        SystemInfoSection? systemInfo = null) =>
        Build(ErrorParser.Parse(rawText), maxErrorChars, recentEvents, codeContext, systemInfo);

    /// <summary>
    /// Build a prompt from an already-parsed error. When <paramref name="recentEvents"/> is
    /// provided (even if empty), a "Recent Windows events" section is inserted between the
    /// error text and the closing question; when null, no events section is built at all.
    /// <paramref name="codeContext"/> (step 7) works the same way for the "Active VS Code file"
    /// section, which is inserted after the events section. <paramref name="systemInfo"/>
    /// (step 8) works the same way for "System information", inserted after the code section.
    /// </summary>
    public static PromptBuildResult Build(
        ParsedError error,
        int maxErrorChars,
        IReadOnlyList<EventLogEntry>? recentEvents = null,
        CodeContextSection? codeContext = null,
        SystemInfoSection? systemInfo = null)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (maxErrorChars < 1)
        {
            maxErrorChars = 1; // guard: a nonsense limit must not produce an empty/negative slice
        }

        var raw = error.RawText ?? string.Empty;
        var (body, wasTruncated, included, original) = Truncate(raw, maxErrorChars);

        var sb = new StringBuilder();
        sb.Append(Instruction).Append("\n\n");

        sb.Append("## Detected error\n");
        sb.Append("- Language: ").Append(DescribeLanguage(error.Language)).Append('\n');
        if (!string.IsNullOrWhiteSpace(error.ErrorType))
        {
            sb.Append("- Type: ").Append(error.ErrorType).Append('\n');
        }
        if (!string.IsNullOrWhiteSpace(error.Message))
        {
            sb.Append("- Message: ").Append(error.Message).Append('\n');
        }
        if (!string.IsNullOrWhiteSpace(error.FilePath) || error.LineNumber is not null)
        {
            var location = error.FilePath ?? "(unknown file)";
            if (error.LineNumber is { } line)
            {
                location += ":" + line;
            }
            sb.Append("- Location: ").Append(location).Append('\n');
        }
        sb.Append('\n');

        if (error.StackTrace.Count > 0)
        {
            sb.Append("## Stack trace\n");
            foreach (var frame in error.StackTrace)
            {
                sb.Append(frame).Append('\n');
            }
            sb.Append('\n');
        }

        sb.Append("## Error text\n");
        sb.Append(body);
        if (wasTruncated)
        {
            sb.Append("\n\n[… error text truncated: showing first ")
              .Append(included)
              .Append(" of ")
              .Append(original)
              .Append(" characters …]");
        }

        var eventCount = 0;
        var eventsWasTruncated = false;
        if (recentEvents is not null)
        {
            // Step 6: recent Event Viewer context (Application + System, Error/Warning).
            // Same char budget as the error text; the formatter caps entries and notes omissions.
            var events = EventLogFormatter.FormatSection(recentEvents, maxErrorChars);
            sb.Append("\n\n").Append(events.Section);
            eventCount = events.EntriesIncluded;
            eventsWasTruncated = events.WasTruncated;
        }

        var codeWasTruncated = false;
        if (codeContext is not null)
        {
            // Step 7: the file open in VS Code (if any). The formatter already applied the
            // char budget and omission note; we just record the flag for the status line.
            sb.Append("\n\n").Append(codeContext.Section);
            codeWasTruncated = codeContext.WasTruncated;
        }

        var systemInfoWasTruncated = false;
        if (systemInfo is not null)
        {
            // Step 8: basic system info (secret-free). Same pattern: formatter applied the
            // budget; record the flag for the status line.
            sb.Append("\n\n").Append(systemInfo.Section);
            systemInfoWasTruncated = systemInfo.WasTruncated;
        }

        sb.Append("\n\nBased on the above, what is the most likely cause and how do I fix it?");

        return new PromptBuildResult
        {
            Prompt = sb.ToString(),
            WasTruncated = wasTruncated,
            OriginalLength = original,
            IncludedLength = included,
            EventCount = eventCount,
            EventsWasTruncated = eventsWasTruncated,
            CodeWasTruncated = codeWasTruncated,
            SystemInfoWasTruncated = systemInfoWasTruncated,
        };
    }

    /// <summary>
    /// Cuts <paramref name="text"/> to <paramref name="maxChars"/> characters. The caller adds a
    /// visible truncation note; this only decides how much content fits.
    /// </summary>
    private static (string body, bool truncated, int included, int original) Truncate(string text, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            return (text, false, text.Length, text.Length);
        }

        return (text[..maxChars], true, maxChars, text.Length);
    }

    private static string DescribeLanguage(ErrorLanguage language) => language switch
    {
        ErrorLanguage.CSharp => "C#",
        ErrorLanguage.Python => "Python",
        ErrorLanguage.JavaScript => "JavaScript",
        ErrorLanguage.PowerShell => "PowerShell",
        ErrorLanguage.Generic => "generic",
        _ => "unknown",
    };
}