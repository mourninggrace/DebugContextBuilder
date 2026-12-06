using System.Text.RegularExpressions;

namespace DebugContextBuilder.Core;

/// <summary>
/// Best-effort parser that turns raw error text (from any app) into a structured
/// <see cref="ParsedError"/>: language, error type, message, file:line, and stack trace.
///
/// This is intentionally heuristic — error text comes from countless tools with no schema.
/// The goal is to pull out whatever structure is present, never to throw, and to fall back
/// to <see cref="ErrorLanguage.Generic"/> (or <see cref="ErrorLanguage.Unknown"/> for blank
/// input) rather than mis-classify confidently.
/// </summary>
public static class ErrorParser
{
    // ---- Language signals -------------------------------------------------------------

    private static readonly Regex PyTraceback =
        new(@"Traceback \(most recent call last\)", RegexOptions.Compiled);

    private static readonly Regex PsStrong =
        new(@"(?m)(At line:\d+|FullyQualifiedErrorId|\+\s*CategoryInfo|MissingClosingCurlyBrace|UnexpectedToken)",
            RegexOptions.Compiled);

    // ---- C# ---------------------------------------------------------------------------

    // The path must start with a drive letter (C:\ or C:/) or a slash, so we never grab the
    // leading "   at Namespace.Method() in " text of a stack frame.
    private static readonly Regex CsFileLine =
        new(@"(?<path>(?:[A-Za-z]:[\\/]|/)[^\r\n:;]*?\.cs):line\s+(?<line>\d+)", RegexOptions.Compiled);

    private static readonly Regex CsException =
        new(@"\b(?<type>(?:[A-Za-z_][A-Za-z0-9_]*\.)*[A-Za-z_][A-Za-z0-9_]*Exception)\b", RegexOptions.Compiled);

    // ---- Python ----------------------------------------------------------------------

    private static readonly Regex PyFileLine =
        new(@"File \""(?<path>[^""]+)"", line (?<line>\d+)", RegexOptions.Compiled);

    // A final traceback error line: "ValueError: bad" or just "KeyboardInterrupt".
    private static readonly Regex PyErrorLine =
        new(@"^(?<type>[A-Za-z_][A-Za-z0-9_.]*)(?::\s*(?<msg>.*))?$",
            RegexOptions.Compiled | RegexOptions.Multiline);

    // ---- JavaScript ------------------------------------------------------------------

    private static readonly Regex JsFileLineCol =
        new(@"at\s+[^\r\n(]*\((?<path>[^):]+):(?<line>\d+):(?<col>\d+)\)", RegexOptions.Compiled);

    private static readonly Regex JsFrame =
        new(@"^\s*at\s+[^\r\n]*:\d+:\d+", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex JsError =
        new(@"\b(?<type>(?:[A-Za-z]+)?Error)\b", RegexOptions.Compiled);

    // ---- Shared ----------------------------------------------------------------------

    // Multiline so "^" matches the start of every line, not just the whole string; otherwise a
    // C# exception whose stack frames appear after the first line is never seen as a frame.
    private static readonly Regex StackFrameLine =
        new(@"^\s*at\s+\S", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex AnyExceptionLike =
        new(@"\b(?<type>(?:[A-Za-z_][A-Za-z0-9_]*\.)*[A-Za-z_][A-Za-z0-9_]*(?:Exception|Error))\b",
            RegexOptions.Compiled);

    /// <summary>Parse raw error text. Never throws; blank input yields an Unknown result.</summary>
    public static ParsedError Parse(string? text)
    {
        var raw = text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new ParsedError { Language = ErrorLanguage.Unknown, RawText = raw };
        }

        var normalized = raw.Replace("\r\n", "\n").TrimEnd('\n');
        var lines = normalized.Split('\n');
        var language = DetectLanguage(normalized);

        string? errorType;
        string? message;
        string? filePath;
        int? lineNumber;
        IReadOnlyList<string> stack;

        switch (language)
        {
            case ErrorLanguage.Python:
                ParsePython(normalized, lines, out errorType, out message, out filePath, out lineNumber, out stack);
                break;
            case ErrorLanguage.PowerShell:
                ParsePowerShell(normalized, out errorType, out message, out filePath, out lineNumber, out stack);
                break;
            case ErrorLanguage.JavaScript:
                ParseJavaScript(normalized, out errorType, out message, out filePath, out lineNumber, out stack);
                break;
            case ErrorLanguage.CSharp:
                ParseCSharp(normalized, lines, out errorType, out message, out filePath, out lineNumber, out stack);
                break;
            default:
                ParseGeneric(normalized, out errorType, out message, out filePath, out lineNumber, out stack);
                break;
        }

        return new ParsedError
        {
            Language = language,
            ErrorType = errorType,
            Message = message,
            FilePath = filePath,
            LineNumber = lineNumber,
            StackTrace = stack,
            RawText = raw,
        };
    }

    private static ErrorLanguage DetectLanguage(string text)
    {
        if (PyTraceback.IsMatch(text) || PyFileLine.IsMatch(text))
        {
            return ErrorLanguage.Python;
        }

        if (PsStrong.IsMatch(text))
        {
            return ErrorLanguage.PowerShell;
        }

        // C# vs JavaScript both use "at ..." frames; distinguish by file shape.
        if (CsFileLine.IsMatch(text))
        {
            return ErrorLanguage.CSharp;
        }

        if (JsFileLineCol.IsMatch(text) || JsFrame.IsMatch(text))
        {
            return ErrorLanguage.JavaScript;
        }

        // No explicit frame: fall back to an exception/error token plus a generic frame shape.
        var hasException = CsException.IsMatch(text) || JsError.IsMatch(text) || AnyExceptionLike.IsMatch(text);
        var hasFrame = StackFrameLine.IsMatch(text);
        if (hasException && hasFrame)
        {
            // .cs already handled above; a bare "at X" with an Exception token reads as C#.
            return text.Contains(".js", StringComparison.OrdinalIgnoreCase)
                ? ErrorLanguage.JavaScript
                : ErrorLanguage.CSharp;
        }

        if (hasException)
        {
            return ErrorLanguage.Generic;
        }

        return ErrorLanguage.Generic;
    }

    private static void ParseCSharp(string text, string[] lines,
        out string? errorType, out string? message, out string? filePath, out int? lineNumber,
        out IReadOnlyList<string> stack)
    {
        errorType = null;
        message = null;
        filePath = null;
        lineNumber = null;
        stack = ExtractStack(lines);

        var exMatch = CsException.Match(text);
        if (exMatch.Success)
        {
            errorType = exMatch.Groups["type"].Value;
            message = MessageAfterTypeOnLine(text, exMatch.Groups["type"].Value);
        }

        var flMatch = CsFileLine.Match(text);
        if (flMatch.Success)
        {
            filePath = flMatch.Groups["path"].Value;
            lineNumber = ParseInt(flMatch.Groups["line"].Value);
        }
    }

    private static void ParsePython(string text, string[] lines,
        out string? errorType, out string? message, out string? filePath, out int? lineNumber,
        out IReadOnlyList<string> stack)
    {
        errorType = null;
        message = null;
        filePath = null;
        lineNumber = null;
        stack = Array.Empty<string>();

        // The deepest frame (last "File ..." line) is where the error was raised.
        Match? lastFile = null;
        foreach (Match m in PyFileLine.Matches(text))
        {
            lastFile = m;
        }

        if (lastFile is { Success: true })
        {
            filePath = lastFile.Groups["path"].Value;
            lineNumber = ParseInt(lastFile.Groups["line"].Value);
        }

        // The final non-indented "Type: message" line is the raised exception.
        string? finalErrorLine = null;
        foreach (var line in lines)
        {
            if (line.StartsWith(' ') || line.StartsWith('\t'))
            {
                continue; // indented source line inside the traceback
            }

            if (line.StartsWith("Traceback", StringComparison.Ordinal))
            {
                continue;
            }

            if (PyErrorLine.IsMatch(line))
            {
                finalErrorLine = line;
            }
        }

        if (finalErrorLine is not null && PyErrorLine.Match(finalErrorLine) is { Success: true } errMatch)
        {
            errorType = errMatch.Groups["type"].Value;
            if (errMatch.Groups["msg"].Success && errMatch.Groups["msg"].Length > 0)
            {
                message = errMatch.Groups["msg"].Value;
            }
        }
    }

    private static void ParseJavaScript(string text, out string? errorType, out string? message,
        out string? filePath, out int? lineNumber, out IReadOnlyList<string> stack)
    {
        errorType = null;
        message = null;
        filePath = null;
        lineNumber = null;
        stack = ExtractStack(text.Split('\n'));

        var errMatch = JsError.Match(text);
        if (errMatch.Success)
        {
            errorType = errMatch.Groups["type"].Value;
            message = MessageAfterTypeOnLine(text, errMatch.Groups["type"].Value);
        }

        var flMatch = JsFileLineCol.Match(text);
        if (flMatch.Success)
        {
            filePath = flMatch.Groups["path"].Value;
            lineNumber = ParseInt(flMatch.Groups["line"].Value);
        }
    }

    private static void ParsePowerShell(string text, out string? errorType, out string? message,
        out string? filePath, out int? lineNumber, out IReadOnlyList<string> stack)
    {
        errorType = null;
        message = null;
        filePath = null;
        lineNumber = null;
        stack = Array.Empty<string>();

        // FullyQualifiedErrorId carries the .NET type, e.g.
        // "System.IO.FileNotFoundException,Microsoft.PowerShell.Commands.GetItemCommand".
        var fqid = Regex.Match(text, @"FullyQualifiedErrorId\s*:\s*(?<id>[^\s,]+)");
        if (fqid.Success)
        {
            errorType = fqid.Groups["id"].Value;
        }
        else
        {
            var exLike = AnyExceptionLike.Match(text);
            if (exLike.Success)
            {
                errorType = exLike.Groups["type"].Value;
            }
        }

        // First line is typically "CommandName : message".
        var firstLine = text.Split('\n')[0].Trim();
        var sep = firstLine.IndexOf(" : ", StringComparison.Ordinal);
        message = sep >= 0 ? firstLine[(sep + 3)..].Trim() : firstLine;
        if (message.Length == 0)
        {
            message = null;
        }

        // "At line:1 char:1" gives a line number (no file path in most PS errors).
        var atLine = Regex.Match(text, @"At line:(?<line>\d+)");
        if (atLine.Success)
        {
            lineNumber = ParseInt(atLine.Groups["line"].Value);
        }
    }

    private static void ParseGeneric(string text, out string? errorType, out string? message,
        out string? filePath, out int? lineNumber, out IReadOnlyList<string> stack)
    {
        errorType = null;
        message = null;
        filePath = null;
        lineNumber = null;
        stack = ExtractStack(text.Split('\n'));

        var exLike = AnyExceptionLike.Match(text);
        if (exLike.Success)
        {
            errorType = exLike.Groups["type"].Value;
            message = MessageAfterTypeOnLine(text, exLike.Groups["type"].Value);
        }

        if (message is null)
        {
            var firstNonEmpty = text.Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
            message = firstNonEmpty?.Trim();
            if (message is { Length: 0 })
            {
                message = null;
            }
        }
    }

    // ---- Helpers ---------------------------------------------------------------------

    private static IReadOnlyList<string> ExtractStack(string[] lines)
    {
        var frames = lines.Where(l => StackFrameLine.IsMatch(l)).Select(l => l.Trim()).ToArray();
        return frames;
    }

    /// <summary>
    /// Returns the text after "<c>type</c>: " on the same line, or null if the type is not
    /// followed by a colon-separated message.
    /// </summary>
    private static string? MessageAfterTypeOnLine(string text, string type)
    {
        foreach (var line in text.Split('\n'))
        {
            var idx = line.IndexOf(type, StringComparison.Ordinal);
            if (idx < 0)
            {
                continue;
            }

            var after = line[(idx + type.Length)..];
            if (after.StartsWith(": ", StringComparison.Ordinal) && after.Length > 2)
            {
                return after[2..].Trim();
            }

            return null;
        }

        return null;
    }

    private static int? ParseInt(string value) =>
        int.TryParse(value, out var n) ? n : null;
}