using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

/// <summary>
/// Pure formatting tests for the "## System information" section (step 8): bullets for known
/// values, "(unknown)" for missing ones, and a character budget with a visible omission note.
/// </summary>
public class SystemInfoFormatterTests
{
    private static SystemInfoSnapshot Full() => new()
    {
        OsDescription = "Microsoft Windows 11.0.26100",
        OsArchitecture = "X64",
        WindowsEdition = "Windows 11 Pro (24H2)",
        DotsNetVersion = ".NET 10.0.11",
        Is64BitProcess = true,
        ProcessorCount = 16,
        TotalMemoryBytes = 32L * 1024 * 1024 * 1024,
        SystemDriveTotalBytes = 1_000_302_100_275L,
        SystemDriveFreeBytes = 132_871_652_166L,
    };

    [Fact]
    public void FormatSection_FullSnapshot_RendersAllBullets()
    {
        var result = SystemInfoFormatter.FormatSection(Full(), maxChars: 4000);

        Assert.StartsWith("## System information\n", result.Section);
        Assert.Contains("- OS: Windows 11 Pro (24H2), Microsoft Windows 11.0.26100 (X64)", result.Section);
        Assert.Contains("- Runtime: .NET 10.0.11 (64-bit process)", result.Section);
        Assert.Contains("- CPU: 16 logical processor(s)", result.Section);
        Assert.Contains("- Memory: 32.0 GB total", result.Section);
        Assert.Contains("- System disk:", result.Section);
        Assert.Contains("free of", result.Section);
        Assert.False(result.WasTruncated);
        Assert.DoesNotContain("omitted", result.Section);
    }

    [Fact]
    public void FormatSection_EmptySnapshot_SaysUnknownEverywhere()
    {
        var result = SystemInfoFormatter.FormatSection(new SystemInfoSnapshot(), maxChars: 4000);

        Assert.Contains("## System information", result.Section);
        Assert.Contains("OS: (unknown)", result.Section);
        Assert.Contains("Runtime: (unknown)", result.Section);
        Assert.DoesNotContain("64-bit process", result.Section); // unknown stays unknown
        Assert.Contains("CPU: (unknown)", result.Section);
        Assert.Contains("Memory: (unknown)", result.Section);
        Assert.DoesNotContain("System disk:", result.Section); // no drive info at all -> no bullet
        Assert.False(result.WasTruncated);
    }

    [Fact]
    public void FormatSection_NoEditionOrArchitecture_PlainOsLine()
    {
        var result = SystemInfoFormatter.FormatSection(
            new SystemInfoSnapshot { OsDescription = "Microsoft Windows 11.0.26100" }, maxChars: 4000);

        Assert.Contains("- OS: Microsoft Windows 11.0.26100", result.Section);
    }

    [Fact]
    public void FormatSection_DriveTotalWithoutFree_NotesUnknownFree()
    {
        var result = SystemInfoFormatter.FormatSection(
            new SystemInfoSnapshot { SystemDriveTotalBytes = 500L * 1024 * 1024 * 1024 }, maxChars: 4000);

        Assert.Contains("- System disk: (unknown) free of 500.0 GB", result.Section);
    }

    [Fact]
    public void FormatSection_TinyBudget_OmitsAllLinesWithNote()
    {
        var result = SystemInfoFormatter.FormatSection(Full(), maxChars: 30);

        Assert.True(result.WasTruncated);
        Assert.Contains("5 system info line(s) omitted", result.Section);
        Assert.StartsWith("## System information\n", result.Section);
    }

    [Fact]
    public void FormatSection_BudgetCutsSomeLines_KeepsWhatFits()
    {
        // Header is 22 chars; only the first bullet (~60 chars) can never fit in 40, so use a
        // budget that fits the OS bullet but not all five.
        var result = SystemInfoFormatter.FormatSection(Full(), maxChars: 130);

        Assert.True(result.WasTruncated);
        Assert.Contains("- OS:", result.Section);
        Assert.Contains("omitted", result.Section);
    }

    [Theory]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(1536L * 1024, "1.5 MB")]
    [InlineData(1536L * 1024 * 1024, "1.5 GB")]
    public void FormatBytes_RoundTrips(long bytes, string expected)
    {
        Assert.Equal(expected, SystemInfoFormatter.FormatBytes(bytes));
    }
}