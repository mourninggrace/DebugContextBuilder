namespace DebugContextBuilder.Core;

/// <summary>
/// Everything the app could learn about the file open in Visual Studio Code (step 7). Produced
/// by the app's <c>VsCodeService</c> (window enumeration, workspace lookup, file reading);
/// consumed by <see cref="CodeContextFormatter"/>, which is pure. Every field is optional —
/// the formatter degrades gracefully for each combination.
/// </summary>
public sealed class CodeContext
{
    /// <summary>False when no Visual Studio Code window could be found at all.</summary>
    public bool VsCodeWindowFound { get; init; }

    /// <summary>File name of the active editor, from the window title (null = no file editor / unknown).</summary>
    public string? FileName { get; init; }

    /// <summary>Full path on disk, when one could be resolved (null = unresolved).</summary>
    public string? FilePath { get; init; }

    /// <summary>Why the file could not be read, when it was resolved but reading failed.</summary>
    public string? ReadError { get; init; }

    /// <summary>File content by line (null when the file was not read).</summary>
    public IReadOnlyList<string>? FileLines { get; init; }

    /// <summary>1-based line to centre the snippet on, when the captured error points at this file.</summary>
    public int? ErrorLine { get; init; }

    /// <summary>True when VS Code showed the unsaved-changes marker (●) for this editor.</summary>
    public bool HasUnsavedChanges { get; init; }
}

/// <summary>Output of <see cref="CodeContextFormatter.FormatSection"/>: the markdown block for the prompt.</summary>
public sealed class CodeContextSection
{
    /// <summary>The markdown block to insert into the prompt (always non-empty).</summary>
    public required string Section { get; init; }

    /// <summary>True when the snippet hit the character budget and lines were omitted.</summary>
    public bool WasTruncated { get; init; }
}