using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

/// <summary>
/// Pure formatting tests for the "## Active VS Code file" section (step 7): every degradation
/// must say plainly what happened, the normal path must produce a fenced, numbered snippet, and
/// the character budget must truncate with a visible note.
/// </summary>
public class CodeContextFormatterTests
{
    private static CodeContext Ctx(
        bool windowFound = true,
        string? fileName = "sample.cs",
        string? filePath = @"C:\proj\sample.cs",
        string? readError = null,
        IReadOnlyList<string>? lines = null,
        int? errorLine = null,
        bool dirty = false) =>
        new()
        {
            VsCodeWindowFound = windowFound,
            FileName = fileName,
            FilePath = filePath,
            ReadError = readError,
            FileLines = lines,
            ErrorLine = errorLine,
            HasUnsavedChanges = dirty,
        };

    // ---- Degradations ------------------------------------------------------------------

    [Fact]
    public void FormatSection_NoWindow_SaysSo()
    {
        var result = CodeContextFormatter.FormatSection(Ctx(windowFound: false), maxChars: 4000);

        Assert.Contains("No Visual Studio Code window was found", result.Section);
        Assert.False(result.WasTruncated);
    }

    [Fact]
    public void FormatSection_NoFileEditor_SaysWelcomePage()
    {
        var result = CodeContextFormatter.FormatSection(Ctx(fileName: null, filePath: null), maxChars: 4000);

        Assert.Contains("no file editor is active", result.Section);
    }

    [Fact]
    public void FormatSection_UnresolvedPath_SaysSo()
    {
        var result = CodeContextFormatter.FormatSection(Ctx(filePath: null, lines: ["x"]), maxChars: 4000);

        Assert.Contains("full path could not be resolved", result.Section);
        Assert.DoesNotContain("x", result.Section.Split('\n').Skip(1).FirstOrDefault() ?? "");
    }

    [Fact]
    public void FormatSection_ReadError_IsReported()
    {
        var result = CodeContextFormatter.FormatSection(
            Ctx(readError: "access denied"), maxChars: 4000);

        Assert.Contains("could not be read (access denied)", result.Section);
    }

    [Fact]
    public void FormatSection_EmptyFile_SaysSo()
    {
        var result = CodeContextFormatter.FormatSection(Ctx(lines: []), maxChars: 4000);

        Assert.Contains("The file is empty.", result.Section);
    }

    // ---- Normal formatting -------------------------------------------------------------

    [Fact]
    public void FormatSection_NormalFile_FencedNumberedSnippet()
    {
        var lines = new[] { "line one", "line two", "line three" };
        var result = CodeContextFormatter.FormatSection(Ctx(lines: lines), maxChars: 4000);

        Assert.StartsWith("## Active VS Code file\n", result.Section);
        Assert.Contains("File: C:\\proj\\sample.cs", result.Section);
        Assert.Contains("Showing the file (3 lines):", result.Section);
        Assert.Contains("```csharp", result.Section); // .cs maps to csharp
        Assert.Contains("1: line one", result.Section);
        Assert.Contains("3: line three", result.Section);
        Assert.False(result.WasTruncated);
    }

    [Fact]
    public void FormatSection_ErrorLine_CentersWindowAroundIt()
    {
        var lines = Enumerable.Range(1, 100).Select(i => $"line {i}").ToList();
        var result = CodeContextFormatter.FormatSection(Ctx(lines: lines, errorLine: 50), maxChars: 100_000);

        Assert.Contains("Around line 50 of 100", result.Section);
        Assert.Contains("showing lines 25-75", result.Section);
        Assert.Contains("25: line 25", result.Section);
        Assert.Contains("75: line 75", result.Section);
        Assert.DoesNotContain("24: line 24", result.Section);
        Assert.DoesNotContain("76: line 76", result.Section);
    }

    [Fact]
    public void FormatSection_ErrorLineNearStart_ClampsToFirstLine()
    {
        var lines = Enumerable.Range(1, 100).Select(i => $"line {i}").ToList();
        var result = CodeContextFormatter.FormatSection(Ctx(lines: lines, errorLine: 3), maxChars: 100_000);

        Assert.Contains("showing lines 1-28", result.Section);
    }

    [Fact]
    public void FormatSection_ErrorLineOutOfRange_ShowsFileFromTop()
    {
        var lines = new[] { "a", "b", "c", "d", "e" };
        var result = CodeContextFormatter.FormatSection(Ctx(lines: lines, errorLine: 99), maxChars: 4000);

        Assert.Contains("outside the file (5 lines)", result.Section);
        Assert.Contains("1: a", result.Section);
        Assert.Contains("5: e", result.Section);
    }

    [Fact]
    public void FormatSection_BudgetTruncation_NotesOmissionAndClosesFence()
    {
        var lines = Enumerable.Range(1, 1000).Select(i => new string('x', 80)).ToList();
        var result = CodeContextFormatter.FormatSection(Ctx(lines: lines), maxChars: 400);

        Assert.True(result.WasTruncated);
        Assert.Contains("more line(s) omitted", result.Section);

        // The fence must stay closed even when lines were dropped: opening ```lang and the
        // closing ``` both present, in order.
        var fenceOpen = result.Section.IndexOf("```", StringComparison.Ordinal);
        var fenceClose = result.Section.LastIndexOf("```", StringComparison.Ordinal);
        Assert.True(fenceOpen >= 0);
        Assert.True(fenceClose > fenceOpen);
        Assert.True(result.Section.Length <= 400 + 100); // budget + omission note only
    }

    [Fact]
    public void FormatSection_DirtyEditor_NotesOnDiskCopy()
    {
        var result = CodeContextFormatter.FormatSection(
            Ctx(lines: ["x"], dirty: true), maxChars: 4000);

        Assert.Contains("unsaved changes", result.Section);
    }

    [Theory]
    [InlineData(@"C:\proj\app.py", "```python")]
    [InlineData(@"C:\proj\app.js", "```javascript")]
    [InlineData(@"C:\proj\script.ps1", "```powershell")]
    [InlineData(@"C:\proj\readme.unknownext", "```")]
    public void FormatSection_FenceLanguage_FromExtension(string path, string expectedFence)
    {
        var result = CodeContextFormatter.FormatSection(
            Ctx(filePath: path, lines: ["content"]), maxChars: 4000);

        Assert.Contains(expectedFence, result.Section);
    }

    // ---- SelectErrorLine (pure) ----------------------------------------------------------

    private static ParsedError Err(string? filePath, int? line) =>
        new() { FilePath = filePath, LineNumber = line, RawText = "boom" };

    [Fact]
    public void SelectErrorLine_NoFilePathOnError_UsesLine()
    {
        // Nothing contradicts the line, so centring on it is the best guess.
        Assert.Equal(42, CodeContextFormatter.SelectErrorLine(Err(null, 42), @"C:\open\file.cs", "file.cs"));
    }

    [Fact]
    public void SelectErrorLine_ErrorPathMatchesResolvedFile_UsesLine()
    {
        Assert.Equal(7, CodeContextFormatter.SelectErrorLine(
            Err(@"C:\open\file.cs", 7), @"C:\open\file.cs", "file.cs"));
    }

    [Fact]
    public void SelectErrorLine_ErrorPathNamesDifferentFile_ReturnsNull()
    {
        Assert.Null(CodeContextFormatter.SelectErrorLine(
            Err(@"C:\other\file.cs", 7), @"C:\open\file.cs", "file.cs"));
    }

    [Fact]
    public void SelectErrorLine_UnresolvedPath_FallsBackToOpenFileName()
    {
        Assert.Equal(7, CodeContextFormatter.SelectErrorLine(
            Err(@"C:\somewhere\file.cs", 7), resolvedFilePath: null, openFileName: "file.cs"));
        Assert.Null(CodeContextFormatter.SelectErrorLine(
            Err(@"C:\somewhere\other.cs", 7), resolvedFilePath: null, openFileName: "file.cs"));
    }

    [Fact]
    public void SelectErrorLine_NoOrInvalidLineNumber_ReturnsNull()
    {
        Assert.Null(CodeContextFormatter.SelectErrorLine(Err(null, null), @"C:\open\file.cs", "file.cs"));
        Assert.Null(CodeContextFormatter.SelectErrorLine(Err(null, 0), @"C:\open\file.cs", "file.cs"));
        Assert.Null(CodeContextFormatter.SelectErrorLine(Err(null, -3), @"C:\open\file.cs", "file.cs"));
    }
}