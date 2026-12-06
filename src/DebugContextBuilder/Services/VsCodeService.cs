using System.IO;
using System.Text;
using System.Text.Json;
using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// Step 7: finds the Visual Studio Code window, works out which file is open (window title only
/// ever contains file/folder NAMES — verified against real VS Code windows, see NOTES.md),
/// resolves its full path and reads it. All I/O lives here; the parsing/formatting decisions are
/// pure Core code (<see cref="VsCodeTitleParser"/>, <see cref="CodeContextFormatter"/>).
/// The service never throws: every failure degrades to an explicit note in the prompt section.
/// </summary>
internal static class VsCodeService
{
    private const int MaxTitleLength = 1024;

    /// <summary>Files larger than this are skipped rather than read into memory.</summary>
    private const long MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>
    /// Produces the best <see cref="CodeContext"/> we can get right now. Safe to call from
    /// <c>Task.Run</c>; never throws.
    /// </summary>
    public static CodeContext GetActiveCodeContext(ParsedError? error)
    {
        try
        {
            var (hwnd, title) = FindVsCodeWindow();
            if (hwnd == IntPtr.Zero || title is null)
            {
                AppLogger.Info("VS Code: no Visual Studio Code window found.");
                return new CodeContext { VsCodeWindowFound = false };
            }

            var info = VsCodeTitleParser.Parse(title);
            if (info is null)
            {
                // Defensive: FindVsCodeWindow only matched titles the parser accepts, but if a
                // title changes mid-enumeration we degrade instead of guessing.
                AppLogger.Info("VS Code: window title could not be parsed; treating as no window.");
                return new CodeContext { VsCodeWindowFound = false };
            }

            AppLogger.Info(
                $"VS Code: window found, title \"{title}\"; editor \"{info.EditorName}\", " +
                $"file \"{info.FileName ?? "(none)"}\", folder hints [{string.Join(", ", info.FolderHints)}], " +
                $"unsaved={(info.HasUnsavedChanges ? "yes" : "no")}.");

            var resolved = ResolveFilePath(info, error);
            return BuildContext(info, resolved, error);
        }
        catch (Exception ex)
        {
            // Belt-and-braces: a detection failure must never break the capture flow.
            AppLogger.Error("VS Code detection failed.", ex);
            return new CodeContext { VsCodeWindowFound = false };
        }
    }

    /// <summary>
    /// Enumerates top-level windows and returns the Visual Studio Code one: the foreground
    /// window if it is VS Code, otherwise the topmost in Z-order (EnumWindows returns
    /// topmost-first). Titles are checked with the same parser the tests cover.
    /// </summary>
    private static (IntPtr Hwnd, string? Title) FindVsCodeWindow()
    {
        var foregroundHwnd = NativeMethods.GetForegroundWindow();
        IntPtr foundHwnd = IntPtr.Zero;
        string? foundTitle = null;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hWnd))
            {
                return true;
            }

            var length = NativeMethods.GetWindowTextLength(hWnd);
            if (length <= 0 || length > MaxTitleLength)
            {
                return true; // no title, or suspiciously long — skip cheaply
            }

            var sb = new StringBuilder(length + 1);
            NativeMethods.GetWindowText(hWnd, sb, sb.Capacity);
            var title = sb.ToString();
            if (VsCodeTitleParser.Parse(title) is null)
            {
                return true;
            }

            if (hWnd == foregroundHwnd)
            {
                foundHwnd = hWnd;
                foundTitle = title;
                return false; // stop — the foreground VS Code window wins
            }

            if (foundHwnd == IntPtr.Zero)
            {
                foundHwnd = hWnd; // keep the first (topmost) match as fallback
                foundTitle = title;
            }

            return true;
        }, IntPtr.Zero);

        return (foundHwnd, foundTitle);
    }

    /// <summary>
    /// Resolves the open file's full path. Order: (1) the captured error's own path when it
    /// names the same file and exists on disk; (2) the folder name from the title matched
    /// against VS Code's workspaceStorage; (3) null (the section says so honestly).
    /// </summary>
    private static string? ResolveFilePath(VsCodeTitleInfo info, ParsedError? error)
    {
        var fileName = info.FileName;
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        // (1) The error itself often carries a full path — trust it when it agrees with the title.
        if (error?.FilePath is { } errorPath)
        {
            try
            {
                if (Path.GetFileName(errorPath).Equals(fileName, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(errorPath))
                {
                    AppLogger.Info($"VS Code: resolved via captured error path: {errorPath}");
                    return errorPath;
                }
            }
            catch (ArgumentException)
            {
                // Path with invalid characters (badly parsed error) — fall through to (2).
            }
        }

        // (2) Folder hint (title middle segment) → workspaceStorage lookup.
        var folderHint = info.FolderHints.Count > 0 ? info.FolderHints[^1] : null;
        if (!string.IsNullOrEmpty(folderHint))
        {
            var root = FindWorkspaceRoot(folderHint);
            if (!string.IsNullOrEmpty(root))
            {
                try
                {
                    var candidate = Path.Combine(root!, fileName);
                    if (File.Exists(candidate))
                    {
                        AppLogger.Info($"VS Code: resolved inside workspace '{folderHint}': {candidate}");
                        return candidate;
                    }

                    AppLogger.Info($"VS Code: workspace root '{root}' does not contain '{fileName}'.");
                }
                catch (ArgumentException)
                {
                    // Illegal path characters — leave unresolved.
                }
            }
            else
            {
                AppLogger.Info($"VS Code: no workspaceStorage entry matches folder '{folderHint}'.");
            }
        }

        return null;
    }

    /// <summary>
    /// Scans %APPDATA%\Code\User\workspaceStorage\*\workspace.json for an entry whose folder URI
    /// ends with <paramref name="folderName"/>. When several match, the most recently written
    /// workspace.json wins (VS Code creates a new hash directory when a folder is re-opened).
    /// </summary>
    private static string? FindWorkspaceRoot(string folderName)
    {
        var storageRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Code", "User", "workspaceStorage");
        if (!Directory.Exists(storageRoot))
        {
            return null;
        }

        string? bestRoot = null;
        var bestWriteUtc = DateTime.MinValue;

        foreach (var dir in Directory.EnumerateDirectories(storageRoot))
        {
            var wsFile = Path.Combine(dir, "workspace.json");
            try
            {
                if (!File.Exists(wsFile))
                {
                    continue;
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(wsFile));
                if (!doc.RootElement.TryGetProperty("folder", out var folderProp))
                {
                    continue; // empty-workspace entries have no "folder"
                }

                var root = LocalPathFromFolderUri(folderProp.GetString());
                if (root is null)
                {
                    continue;
                }

                var lastSegment = Path.GetFileName(root!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!lastSegment.Equals(folderName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var writeUtc = File.GetLastWriteTimeUtc(wsFile);
                if (writeUtc > bestWriteUtc)
                {
                    bestWriteUtc = writeUtc;
                    bestRoot = root;
                }
            }
            catch (Exception ex)
            {
                // One unreadable workspace entry must not sink the whole lookup.
                AppLogger.Info($"VS Code: skipping workspace entry '{dir}': {ex.Message}");
            }
        }

        return bestRoot;
    }

    /// <summary>
    /// Converts a workspace.json "folder" value (e.g. <c>file:///c%3A/Users/x/proj</c>) to a
    /// Windows path. Uri.LocalPath yields "/c:/Users/x/proj" — the leading slash before the
    /// drive letter is stripped.
    /// </summary>
    private static string? LocalPathFromFolderUri(string? uriText)
    {
        if (string.IsNullOrEmpty(uriText))
        {
            return null;
        }

        try
        {
            if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri) || !uri.IsFile)
            {
                return null;
            }

            var path = uri.LocalPath;
            if (path.Length > 2 && path[0] == '/' && char.IsLetter(path[1]) && path[2] == ':')
            {
                path = path[1..];
            }

            return path.Replace('/', Path.DirectorySeparatorChar);
        }
        catch (Exception ex)
        {
            AppLogger.Info($"VS Code: bad folder URI '{uriText}': {ex.Message}");
            return null;
        }
    }

    /// <summary>Reads the resolved file (with a size cap) and picks the error line, then packages everything.</summary>
    private static CodeContext BuildContext(VsCodeTitleInfo info, string? resolvedPath, ParsedError? error)
    {
        IReadOnlyList<string>? lines = null;
        string? readError = null;

        if (resolvedPath is not null)
        {
            try
            {
                var fi = new FileInfo(resolvedPath);
                if (!fi.Exists)
                {
                    readError = "file not found on disk";
                }
                else if (fi.Length > MaxFileBytes)
                {
                    readError = $"file is {fi.Length / (1024 * 1024)} MB (over the 5 MB read limit)";
                    AppLogger.Info($"VS Code: skipped large file {resolvedPath} ({fi.Length} bytes).");
                }
                else
                {
                    lines = File.ReadAllLines(resolvedPath);
                    AppLogger.Info($"VS Code: read {resolvedPath} ({lines.Count} lines).");
                }
            }
            catch (Exception ex)
            {
                readError = ex.Message;
                AppLogger.Error($"VS Code: failed to read '{resolvedPath}'.", ex);
            }
        }

        // Pure decision (unit-tested): only centre on the error line when it plausibly refers
        // to the open file.
        var errorLine = error is null ? null : CodeContextFormatter.SelectErrorLine(error, resolvedPath, info.FileName);

        return new CodeContext
        {
            VsCodeWindowFound = true,
            FileName = info.FileName,
            FilePath = resolvedPath,
            ReadError = readError,
            FileLines = lines,
            ErrorLine = errorLine,
            HasUnsavedChanges = info.HasUnsavedChanges,
        };
    }
}