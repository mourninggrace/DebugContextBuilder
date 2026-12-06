using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

public class PromptBuilderTests
{
    // A realistic C# error used across several tests.
    private const string CSharpError = """
        Unhandled exception. System.NullReferenceException: Object reference not set to an instance of an object.
           at MyApp.Program.Main() in C:\src\App\Program.cs:line 42
           at System.RuntimeMethodHandle.InvokeMethod(Object target, Void** arguments, Signature sig, Boolean isConstructor)
        """;

    // ---- Structure -------------------------------------------------------------------

    [Fact]
    public void Build_ContainsInstructionAndClosingQuestion()
    {
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.StartsWith(PromptBuilder.Instruction, result.Prompt);
        Assert.Contains("Based on the above, what is the most likely cause and how do I fix it?", result.Prompt);
    }

    [Fact]
    public void Build_IncludesStructuredSummary()
    {
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.Contains("## Detected error", result.Prompt);
        Assert.Contains("- Language: C#", result.Prompt);
        Assert.Contains("- Type: System.NullReferenceException", result.Prompt);
        Assert.Contains("- Message: Object reference not set to an instance of an object.", result.Prompt);
        Assert.Contains("- Location: C:\\src\\App\\Program.cs:42", result.Prompt);
    }

    [Fact]
    public void Build_IncludesStackTraceSectionWhenPresent()
    {
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.Contains("## Stack trace", result.Prompt);
        Assert.Contains("MyApp.Program.Main", result.Prompt);
    }

    [Fact]
    public void Build_OmitsStackTraceSectionWhenAbsent()
    {
        // Plain text has no stack frames.
        var result = PromptBuilder.BuildFromText("Something went wrong", maxErrorChars: 4000);

        Assert.DoesNotContain("## Stack trace", result.Prompt);
    }

    [Fact]
    public void Build_IncludesRawErrorTextSection()
    {
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.Contains("## Error text", result.Prompt);
        // The raw text is included verbatim when it fits.
        Assert.Contains("System.NullReferenceException", result.Prompt);
    }

    // ---- Truncation ------------------------------------------------------------------

    [Fact]
    public void Build_ShortError_IsNotTruncated()
    {
        var result = PromptBuilder.BuildFromText("boom", maxErrorChars: 4000);

        Assert.False(result.WasTruncated);
        Assert.Equal(4, result.OriginalLength);
        Assert.Equal(4, result.IncludedLength);
        Assert.DoesNotContain("truncated", result.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_LongError_IsTruncatedWithVisibleNote()
    {
        var longText = new string('x', 5000);
        var result = PromptBuilder.BuildFromText(longText, maxErrorChars: 1000);

        Assert.True(result.WasTruncated);
        Assert.Equal(5000, result.OriginalLength);
        Assert.Equal(1000, result.IncludedLength);
        // The prompt must say, in plain words, that text was truncated and how much.
        Assert.Contains("error text truncated", result.Prompt, StringComparison.Ordinal);
        Assert.Contains("showing first 1000 of 5000 characters", result.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TruncatedBody_IsExactlyMaxCharsLong()
    {
        var longText = new string('y', 3000);
        const int max = 500;
        var result = PromptBuilder.BuildFromText(longText, maxErrorChars: max);

        // Slice out the "## Error text" body (between the header and the truncation note) and
        // confirm it is exactly `max` characters — the cut happens at the limit, no more.
        const string header = "## Error text\n";
        const string note = "\n\n[… error text truncated:";
        var start = result.Prompt.IndexOf(header, StringComparison.Ordinal) + header.Length;
        var noteIdx = result.Prompt.IndexOf(note, StringComparison.Ordinal);
        var body = result.Prompt[start..noteIdx];

        Assert.Equal(max, body.Length);
        Assert.Equal(new string('y', max), body);
    }

    [Fact]
    public void Build_ExactlyAtLimit_IsNotTruncated()
    {
        var text = new string('z', 1000);
        var result = PromptBuilder.BuildFromText(text, maxErrorChars: 1000);

        Assert.False(result.WasTruncated);
        Assert.Equal(1000, result.IncludedLength);
    }

    [Fact]
    public void Build_NonPositiveLimit_IsClampedAndDoesNotThrow()
    {
        var ex = Record.Exception(() => PromptBuilder.BuildFromText("hello world", maxErrorChars: 0));
        Assert.Null(ex);

        var result = PromptBuilder.BuildFromText("hello world", maxErrorChars: 0);
        Assert.True(result.WasTruncated);
        Assert.Equal(1, result.IncludedLength); // clamped to 1
    }

    // ---- Guards ----------------------------------------------------------------------

    [Fact]
    public void Build_NullError_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PromptBuilder.Build(null!, maxErrorChars: 100));
    }

    [Fact]
    public void BuildFromText_NullText_DoesNotThrow()
    {
        var ex = Record.Exception(() => PromptBuilder.BuildFromText(null, maxErrorChars: 100));
        Assert.Null(ex);
    }

    // ---- Language labelling ----------------------------------------------------------

    [Theory]
    [InlineData("Traceback (most recent call last):\n  File \"a.py\", line 1\nValueError: x", "Python")]
    [InlineData("TypeError: bad\n    at f (/a/b.js:1:1)", "JavaScript")]
    [InlineData("Get-Item : nope\nAt line:1 char:1\n+ FullyQualifiedErrorId : System.IO.FileNotFoundException,X", "PowerShell")]
    public void Build_LabelsLanguage(string errorText, string expectedLabel)
    {
        var result = PromptBuilder.BuildFromText(errorText, maxErrorChars: 4000);
        Assert.Contains("- Language: " + expectedLabel, result.Prompt, StringComparison.Ordinal);
    }

    // ---- Recent Windows events section (step 6) ------------------------------------------

    private static EventLogEntry SampleEvent(int id = 1000, string message = "The application failed.") =>
        new()
        {
            TimeCreated = new DateTimeOffset(2026, 12, 5, 20, 0, 0, TimeSpan.Zero),
            LogName = "Application",
            Id = id,
            Level = "Error",
            ProviderName = "Application Error",
            Message = message,
        };

    [Fact]
    public void Build_WithEvents_SectionSitsBetweenErrorTextAndClosingQuestion()
    {
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000, recentEvents: [SampleEvent()]);

        var errorTextIdx = result.Prompt.IndexOf("## Error text", StringComparison.Ordinal);
        var eventsIdx = result.Prompt.IndexOf("## Recent Windows events", StringComparison.Ordinal);
        var closingIdx = result.Prompt.IndexOf("Based on the above", StringComparison.Ordinal);

        Assert.True(errorTextIdx >= 0);
        Assert.True(eventsIdx > errorTextIdx);
        Assert.True(closingIdx > eventsIdx);
        Assert.Equal(1, result.EventCount);
        Assert.False(result.EventsWasTruncated);
    }

    [Fact]
    public void Build_WithoutEvents_HasNoEventsSection()
    {
        // Null (default) means "no events were gathered" — the old step-5 behaviour exactly.
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.DoesNotContain("## Recent Windows events", result.Prompt);
        Assert.Equal(0, result.EventCount);
    }

    [Fact]
    public void Build_EmptyEventList_StatesNoEventsFound()
    {
        // An empty (but non-null) list means "we looked and found nothing" — say so explicitly.
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000, recentEvents: []);

        Assert.Contains("## Recent Windows events", result.Prompt);
        Assert.Contains("no events found", result.Prompt);
        Assert.Equal(0, result.EventCount);
    }

    [Fact]
    public void Build_ManyEvents_EntryCapTruncatesAndFlags()
    {
        var events = Enumerable.Range(1, EventLogFormatter.MaxEntries + 5)
            .Select(i => SampleEvent(id: i, message: $"Event {i} occurred."))
            .ToList();

        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 100_000, recentEvents: events);

        Assert.Equal(EventLogFormatter.MaxEntries, result.EventCount);
        Assert.True(result.EventsWasTruncated);
        Assert.Contains("omitted", result.Prompt);
    }

    // ---- Step 7: the VS Code file section -----------------------------------------------

    private static CodeContextSection SampleCodeSection(bool truncated = false) => new()
    {
        Section = "## Active VS Code file\nFile: C:\\proj\\sample.cs\n```\n1: // boom\n```",
        WasTruncated = truncated,
    };

    [Fact]
    public void Build_WithCodeSection_InsertsAfterEventsBeforeClosingQuestion()
    {
        var events = new[] { SampleEvent(id: 1, message: "Event 1 occurred.") };
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000, events, SampleCodeSection());

        var errorIdx = result.Prompt.IndexOf("## Error text", StringComparison.Ordinal);
        var eventsIdx = result.Prompt.IndexOf("## Recent Windows events", StringComparison.Ordinal);
        var codeIdx = result.Prompt.IndexOf("## Active VS Code file", StringComparison.Ordinal);
        var closingIdx = result.Prompt.IndexOf("Based on the above", StringComparison.Ordinal);

        Assert.True(errorIdx < eventsIdx);
        Assert.True(eventsIdx < codeIdx);
        Assert.True(codeIdx < closingIdx);
        Assert.False(result.CodeWasTruncated);
    }

    [Fact]
    public void Build_WithoutCodeSection_HasNoCodeSection()
    {
        // Null (default) keeps the step-6 output exactly.
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.DoesNotContain("## Active VS Code file", result.Prompt);
        Assert.False(result.CodeWasTruncated);
    }

    [Fact]
    public void Build_CodeSectionTruncated_FlagPropagates()
    {
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000, codeContext: SampleCodeSection(truncated: true));

        Assert.True(result.CodeWasTruncated);
    }

    // ---- Step 8: the system info section --------------------------------------------------

    private static SystemInfoSection SampleSystemInfoSection(bool truncated = false) => new()
    {
        Section = "## System information\n- OS: test OS (X64)\n- CPU: 4 logical processor(s)",
        WasTruncated = truncated,
    };

    [Fact]
    public void Build_WithSystemInfoSection_InsertsAfterCodeBeforeClosingQuestion()
    {
        var events = new[] { SampleEvent(id: 1, message: "Event 1 occurred.") };
        var result = PromptBuilder.BuildFromText(
            CSharpError, maxErrorChars: 4000, events, SampleCodeSection(), SampleSystemInfoSection());

        var eventsIdx = result.Prompt.IndexOf("## Recent Windows events", StringComparison.Ordinal);
        var codeIdx = result.Prompt.IndexOf("## Active VS Code file", StringComparison.Ordinal);
        var sysIdx = result.Prompt.IndexOf("## System information", StringComparison.Ordinal);
        var closingIdx = result.Prompt.IndexOf("Based on the above", StringComparison.Ordinal);

        Assert.True(eventsIdx < codeIdx);
        Assert.True(codeIdx < sysIdx);
        Assert.True(sysIdx < closingIdx);
        Assert.False(result.SystemInfoWasTruncated);
    }

    [Fact]
    public void Build_WithoutSystemInfoSection_HasNoSystemSection()
    {
        // Null (default) keeps the step-7 output exactly.
        var result = PromptBuilder.BuildFromText(CSharpError, maxErrorChars: 4000);

        Assert.DoesNotContain("## System information", result.Prompt);
        Assert.False(result.SystemInfoWasTruncated);
    }

    [Fact]
    public void Build_SystemInfoSectionTruncated_FlagPropagates()
    {
        var result = PromptBuilder.BuildFromText(
            CSharpError, maxErrorChars: 4000, systemInfo: SampleSystemInfoSection(truncated: true));

        Assert.True(result.SystemInfoWasTruncated);
    }
}