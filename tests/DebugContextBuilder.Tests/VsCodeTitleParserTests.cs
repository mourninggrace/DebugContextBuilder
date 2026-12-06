using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

/// <summary>
/// Title formats verified against real VS Code windows on this machine (2026-12):
/// "sample.cs - Visual Studio Code" (no folder open),
/// "sample.cs - vscode-test - Visual Studio Code" (folder open),
/// "Welcome - vscode-test - Visual Studio Code" (folder, no file editor).
/// </summary>
public class VsCodeTitleParserTests
{
    [Fact]
    public void Parse_FileOnly_Title()
    {
        var info = VsCodeTitleParser.Parse("sample.cs - Visual Studio Code");

        Assert.NotNull(info);
        Assert.Equal("sample.cs", info!.FileName);
        Assert.Equal("sample.cs", info.EditorName);
        Assert.Empty(info.FolderHints);
        Assert.False(info.HasUnsavedChanges);
    }

    [Fact]
    public void Parse_FileAndFolder_Title()
    {
        var info = VsCodeTitleParser.Parse("sample.cs - vscode-test - Visual Studio Code");

        Assert.NotNull(info);
        Assert.Equal("sample.cs", info!.FileName);
        Assert.Equal(["vscode-test"], info.FolderHints);
        Assert.False(info.HasUnsavedChanges);
    }

    [Fact]
    public void Parse_DirtyMarker_IsStrippedAndFlagged()
    {
        var info = VsCodeTitleParser.Parse("● sample.cs - vscode-test - Visual Studio Code");

        Assert.NotNull(info);
        Assert.Equal("sample.cs", info!.FileName);
        Assert.True(info.HasUnsavedChanges);
    }

    [Fact]
    public void Parse_WelcomePage_HasNoFile()
    {
        var info = VsCodeTitleParser.Parse("Welcome - vscode-test - Visual Studio Code");

        Assert.NotNull(info);
        Assert.Null(info!.FileName);
        Assert.Equal("Welcome", info.EditorName);
        Assert.Equal(["vscode-test"], info.FolderHints);
    }

    [Fact]
    public void Parse_WorkspaceSuffix_HasNoFile()
    {
        var info = VsCodeTitleParser.Parse("myproj (Workspace) - Visual Studio Code");

        Assert.NotNull(info);
        Assert.Null(info!.FileName);
    }

    [Fact]
    public void Parse_LoneAppTitle_IsRecognizedWithoutFile()
    {
        var info = VsCodeTitleParser.Parse("Visual Studio Code");

        Assert.NotNull(info);
        Assert.Null(info!.FileName);
        Assert.Empty(info.FolderHints);
    }

    [Theory]
    [InlineData("Untitled - Notepad")]
    [InlineData("DebugContextBuilder - Visual Studio")] // suffix must be exact
    [InlineData("something - Visual Studio Code-ish")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_NonVsCodeTitles_ReturnNull(string? title)
    {
        Assert.Null(VsCodeTitleParser.Parse(title));
    }

    [Fact]
    public void Parse_EmDashSeparator_IsAccepted()
    {
        // Older VS Code builds used an em dash as the title separator.
        var info = VsCodeTitleParser.Parse("sample.cs — Visual Studio Code");

        Assert.NotNull(info);
        Assert.Equal("sample.cs", info!.FileName);
    }

    [Fact]
    public void Parse_ExtraWhitespace_AroundSeparator_IsTolerated()
    {
        var info = VsCodeTitleParser.Parse("  sample.cs   -   Visual Studio Code  ");

        Assert.NotNull(info);
        Assert.Equal("sample.cs", info!.FileName);
    }

    [Fact]
    public void Parse_MultipleFolderHints_AreKeptInOrder()
    {
        var info = VsCodeTitleParser.Parse("a.cs - outer - inner - Visual Studio Code");

        Assert.NotNull(info);
        Assert.Equal("a.cs", info!.FileName);
        Assert.Equal(["outer", "inner"], info.FolderHints);
    }
}