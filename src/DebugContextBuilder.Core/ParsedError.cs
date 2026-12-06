namespace DebugContextBuilder.Core;

/// <summary>Best-effort classification of the source language of an error text.</summary>
public enum ErrorLanguage
{
    /// <summary>Could not be determined.</summary>
    Unknown = 0,

    /// <summary>.NET / C# (exceptions, <c>at Namespace.Method() in File.cs:line N</c>).</summary>
    CSharp,

    /// <summary>Python (tracebacks, <c>File "...", line N</c>).</summary>
    Python,

    /// <summary>JavaScript / TypeScript (Node or browser stacks, <c>file.js:line:col</c>).</summary>
    JavaScript,

    /// <summary>PowerShell (<c>At line:</c>, <c>FullyQualifiedErrorId</c>, <c>+ CategoryInfo</c>).</summary>
    PowerShell,

    /// <summary>Something that is clearly an error but doesn't match a known shape.</summary>
    Generic,
}

/// <summary>
/// Structured result of parsing an error text. All fields except <see cref="RawText"/> are
/// best-effort and may be null when the input does not expose them.
/// </summary>
public sealed class ParsedError
{
    /// <summary>Detected source language.</summary>
    public ErrorLanguage Language { get; init; } = ErrorLanguage.Unknown;

    /// <summary>Exception / error class name, e.g. <c>System.NullReferenceException</c> or <c>TypeError</c>.</summary>
    public string? ErrorType { get; init; }

    /// <summary>Human-readable error message (usually the text after the type on its line).</summary>
    public string? Message { get; init; }

    /// <summary>Source file path referenced by the error, when one is present.</summary>
    public string? FilePath { get; init; }

    /// <summary>Line number within <see cref="FilePath"/>, when one is present.</summary>
    public int? LineNumber { get; init; }

    /// <summary>Stack-trace frame lines, in the order they appeared.</summary>
    public IReadOnlyList<string> StackTrace { get; init; } = Array.Empty<string>();

    /// <summary>The original, unmodified input text.</summary>
    public string RawText { get; init; } = string.Empty;

    /// <summary>True when at least one structural element (type, file, line, or stack) was found.</summary>
    public bool HasStructure =>
        ErrorType is not null || FilePath is not null || LineNumber is not null || StackTrace.Count > 0;
}