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
    public static PromptBuildResult BuildFromText(string? rawText, int maxErrorChars) =>
        Build(ErrorParser.Parse(rawText), maxErrorChars);

    /// <summary>Build a prompt from an already-parsed error.</summary>
    public static PromptBuildResult Build(ParsedError error, int maxErrorChars)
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
        sb.Append("\n\nBased on the above, what is the most likely cause and how do I fix it?");

        return new PromptBuildResult
        {
            Prompt = sb.ToString(),
            WasTruncated = wasTruncated,
            OriginalLength = original,
            IncludedLength = included,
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