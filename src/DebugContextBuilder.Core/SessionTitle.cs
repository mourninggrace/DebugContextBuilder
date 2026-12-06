namespace DebugContextBuilder.Core;

/// <summary>
/// Derives a short, useful title for a chat session from the built prompt (step 10). Pure
/// logic, no I/O.
///
/// The prompt always starts with the fixed instruction paragraph, then a "## Detected error"
/// block with "- Type:" and "- Message:" lines. The most informative one-line summary is the
/// error message, so we look for those lines first. If neither exists (hand-typed follow-up
/// sessions, unusual prompts) we fall back to the first meaningful content line — skipping
/// blank lines, markdown headings and code fences. The result is whitespace-collapsed and
/// truncated to <paramref name="maxLength"/> characters with a trailing ellipsis.
/// </summary>
public static class SessionTitle
{
    private const string MessagePrefix = "- Message: ";
    private const string TypePrefix = "- Type: ";

    /// <summary>Fallback when nothing usable is found.</summary>
    public const string Untitled = "(untitled session)";

    /// <summary>Default maximum title length (characters, ellipsis included).</summary>
    public const int DefaultMaxLength = 70;

    public static string FromPrompt(string? prompt, int maxLength = DefaultMaxLength)
    {
        if (maxLength < 4)
        {
            maxLength = 4; // guard: an ellipsis needs at least a few characters
        }

        if (string.IsNullOrWhiteSpace(prompt))
        {
            return Untitled;
        }

        string? candidate = null;
        string? firstContentLine = null;
        var inFence = false;

        foreach (var rawLine in prompt.Split('\n'))
        {
            var line = rawLine.Trim();

            // Track code fences: content inside ``` blocks never makes a good title.
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            if (line.StartsWith(MessagePrefix, StringComparison.Ordinal))
            {
                // The error message wins over everything else; stop looking.
                candidate = line[MessagePrefix.Length..];
                break;
            }

            if (candidate is null && line.StartsWith(TypePrefix, StringComparison.Ordinal))
            {
                candidate = line[TypePrefix.Length..]; // keep scanning for a Message line
            }

            if (firstContentLine is null && IsContentLine(line))
            {
                firstContentLine = line;
            }
        }

        candidate ??= firstContentLine;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return Untitled;
        }

        // Collapse any internal whitespace (the candidate can span lines if a value itself
        // contained newlines) into single spaces.
        var collapsed = string.Join(' ', System.Text.RegularExpressions.Regex
            .Split(candidate, @"\s+")
            .Where(part => part.Length > 0));

        if (collapsed.Length == 0)
        {
            return Untitled;
        }

        if (collapsed.Length > maxLength)
        {
            return collapsed[..(maxLength - 1)] + "…";
        }

        return collapsed;
    }

    /// <summary>True for lines worth showing as a fallback title (not blank/heading/fence).</summary>
    private static bool IsContentLine(string line) =>
        line.Length > 0
        && !line.StartsWith('#')
        && !line.StartsWith("```")
        && !line.StartsWith('-'); // skip bullet lines like "- Language: C#"
}