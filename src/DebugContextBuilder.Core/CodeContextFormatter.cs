using System.IO;
using System.Text;

namespace DebugContextBuilder.Core;

/// <summary>
/// Pure formatting of the "## Active VS Code file" prompt section (step 7): picks the lines to
/// show (a window around the error line when the captured error points at this file), numbers
/// them, wraps them in a language fence, and applies a character budget with a visible omission
/// note (AGENTS.md: "show the user what was truncated"). No I/O — the app's <c>VsCodeService</c>
/// finds the window, resolves the path and reads the file.
/// </summary>
public static class CodeContextFormatter
{
    /// <summary>Lines shown above and below the error line, so the failing line lands mid-snippet.</summary>
    public const int LinesAroundError = 25;

    private const string Header = "## Active VS Code file\n";

    /// <summary>
    /// Builds the section. Every degradation (no window, no file editor, unresolved path,
    /// unreadable file, empty file) still produces a section that says plainly what happened —
    /// the model should know the app looked.
    /// </summary>
    public static CodeContextSection FormatSection(CodeContext context, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (maxChars < 1)
        {
            maxChars = 1;
        }

        if (!context.VsCodeWindowFound)
        {
            return Note(Header + "No Visual Studio Code window was found, so no open-file context is included.");
        }

        if (context.FileName is null)
        {
            return Note(Header + "Visual Studio Code is open, but no file editor is active (welcome page).");
        }

        if (context.FilePath is null)
        {
            return Note(Header +
                $"Open file: {context.FileName} — its full path could not be resolved, so its contents are not included.");
        }

        if (context.ReadError is not null)
        {
            return Note(Header +
                $"File: {context.FilePath}\nThe file could not be read ({context.ReadError}), so its contents are not included.");
        }

        var lines = context.FileLines ?? Array.Empty<string>();
        var sb = new StringBuilder();
        sb.Append(Header).Append("File: ").Append(context.FilePath);
        if (context.HasUnsavedChanges)
        {
            sb.Append(" (editor has unsaved changes — this is the on-disk copy)");
        }
        sb.Append('\n');

        if (lines.Count == 0)
        {
            sb.Append("The file is empty.");
            return new CodeContextSection { Section = sb.ToString() };
        }

        // Pick the line window (1-based, inclusive).
        var count = lines.Count;
        int start, end;
        if (context.ErrorLine is { } errorLine)
        {
            if (errorLine >= 1 && errorLine <= count)
            {
                start = Math.Max(1, errorLine - LinesAroundError);
                end = Math.Min(count, errorLine + LinesAroundError);
                sb.Append($"Around line {errorLine} of {count} (the error line from the captured error); showing lines {start}-{end}:");
            }
            else
            {
                start = 1;
                end = count;
                sb.Append($"The error's line ({errorLine}) is outside the file ({count} lines); showing the file from the top:");
            }
        }
        else
        {
            start = 1;
            end = count;
            sb.Append($"Showing the file ({count} lines):");
        }
        sb.Append('\n');

        var width = end.ToString().Length;
        sb.Append("```").Append(FenceLanguage(context.FilePath)).Append('\n');

        var included = 0;
        var omitted = 0;
        for (var i = start; i <= end; i++)
        {
            var line = lines[i - 1];
            if (sb.Length + line.Length + width + 3 > maxChars)
            {
                omitted = end - i + 1;
                break;
            }

            sb.Append(i.ToString().PadLeft(width)).Append(": ").Append(line).Append('\n');
            included++;
        }

        sb.Append("```");
        if (omitted > 0)
        {
            sb.Append($"\n[… {omitted} more line(s) omitted …]");
        }

        return new CodeContextSection
        {
            Section = sb.ToString(),
            WasTruncated = omitted > 0,
        };
    }

    /// <summary>
    /// Decides which line (if any) the snippet should centre on. The captured error's line is
    /// used only when it plausibly refers to the open file: always when the error carries no
    /// file path (best guess — there is nothing to contradict it), never when it names a
    /// different file. Pure so it can be unit-tested.
    /// </summary>
    public static int? SelectErrorLine(ParsedError error, string? resolvedFilePath, string? openFileName)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.LineNumber is not { } line || line < 1)
        {
            return null;
        }

        if (error.FilePath is null)
        {
            return line; // no conflicting path information — centring is the best guess
        }

        var errorFileName = Path.GetFileName(error.FilePath);
        if (!string.IsNullOrEmpty(resolvedFilePath))
        {
            // Both paths are known: require a full match. Comparing file NAMES here would be
            // wrong — C:\other\file.cs and C:\open\file.cs are different files (caught by tests).
            return string.Equals(resolvedFilePath, error.FilePath, StringComparison.OrdinalIgnoreCase)
                ? line
                : null;
        }

        // Path unresolved: fall back to comparing names from the window title.
        return string.Equals(openFileName, errorFileName, StringComparison.OrdinalIgnoreCase) ? line : null;
    }

    /// <summary>Maps a file extension to a markdown fence language tag ("" = plain fence).</summary>
    private static string FenceLanguage(string? path)
    {
        var ext = path is null ? string.Empty : Path.GetExtension(path);
        return ext.ToLowerInvariant() switch
        {
            ".cs" => "csharp",
            ".py" => "python",
            ".js" or ".mjs" or ".cjs" or ".jsx" => "javascript",
            ".ts" or ".tsx" => "typescript",
            ".ps1" or ".psm1" or ".psd1" => "powershell",
            ".json" => "json",
            ".xml" => "xml",
            ".html" or ".htm" => "html",
            ".css" => "css",
            ".md" => "markdown",
            ".c" or ".h" => "c",
            ".cpp" or ".cc" or ".cxx" or ".hpp" => "cpp",
            ".java" => "java",
            ".go" => "go",
            ".rs" => "rust",
            ".rb" => "ruby",
            ".sh" => "bash",
            ".sql" => "sql",
            ".yml" or ".yaml" => "yaml",
            _ => string.Empty,
        };
    }

    private static CodeContextSection Note(string text) => new() { Section = text };
}