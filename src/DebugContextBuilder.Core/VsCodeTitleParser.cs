using System.Text.RegularExpressions;

namespace DebugContextBuilder.Core;

/// <summary>What we could learn from a Visual Studio Code window title (step 7).</summary>
public sealed class VsCodeTitleInfo
{
    /// <summary>The editor segment as shown, e.g. "sample.cs" (dirty marker / workspace suffix removed).</summary>
    public required string EditorName { get; init; }

    /// <summary>File name of the active editor, or null when no file editor is active (welcome page, workspace view).</summary>
    public string? FileName { get; init; }

    /// <summary>Middle title segments — normally the open folder's name (empty when no folder is open).</summary>
    public IReadOnlyList<string> FolderHints { get; init; } = Array.Empty<string>();

    /// <summary>True when the title carried the unsaved-changes marker (●).</summary>
    public bool HasUnsavedChanges { get; init; }
}

/// <summary>
/// Parses Visual Studio Code window titles. The formats below were verified against real VS Code
/// windows on this machine (2026-12): "sample.cs - Visual Studio Code" (file only, no folder),
/// "sample.cs - vscode-test - Visual Studio Code" (folder open), "Welcome - vscode-test - Visual
/// Studio Code" (folder, no file). The separator is an ASCII hyphen in current builds; older
/// builds used an em dash, so both are accepted. Pure logic — the app's VsCodeService feeds it
/// real window titles from EnumWindows.
///
/// Known limitation: VS Code titles never contain a full path, only file/folder NAMES. If the
/// file name itself contains " - " the first segment is ambiguous; accepted for the MVP.
/// </summary>
public static class VsCodeTitleParser
{
    private const string AppSuffix = "Visual Studio Code";

    // " - " (current builds) or " — " (older builds); surrounding whitespace is normalized.
    private static readonly Regex Separator = new(@"\s[-—]\s", RegexOptions.Compiled);

    /// <summary>
    /// Parses a window title. Returns null when the title is not a Visual Studio Code window
    /// (anything whose last " - "-separated segment is not exactly "Visual Studio Code").
    /// </summary>
    public static VsCodeTitleInfo? Parse(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var segments = Separator.Split(title.Trim())
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();

        if (segments.Count == 0 || segments[^1] != AppSuffix)
        {
            return null; // not a Visual Studio Code window
        }

        // A lone "Visual Studio Code" title: the app is open but we can't tell what's in it.
        if (segments.Count == 1)
        {
            return new VsCodeTitleInfo { EditorName = string.Empty, FileName = null };
        }

        var editor = segments[0];
        var hints = segments.Skip(1).Take(segments.Count - 2).ToList();

        var dirty = false;
        if (editor.StartsWith('●'))
        {
            dirty = true;
            editor = editor[1..].TrimStart();
        }

        // "<workspace> (Workspace)" names a saved workspace, and "Welcome" is the start page —
        // neither is a file, so no file editor is active in those cases.
        string? fileName = editor;
        if (editor.EndsWith(" (Workspace)", StringComparison.OrdinalIgnoreCase) ||
            editor.Equals("Welcome", StringComparison.OrdinalIgnoreCase) ||
            fileName.Length == 0)
        {
            fileName = null;
        }

        return new VsCodeTitleInfo
        {
            EditorName = editor,
            FileName = fileName,
            FolderHints = hints,
            HasUnsavedChanges = dirty,
        };
    }
}