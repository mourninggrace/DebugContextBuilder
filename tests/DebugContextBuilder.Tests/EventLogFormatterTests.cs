using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

public class EventLogFormatterTests
{
    // Base time used across tests so assertions are deterministic.
    private static readonly DateTime BaseUtc = new(2026, 12, 5, 20, 0, 0, DateTimeKind.Utc);

    private static EventLogEntry Entry(
        string message = "The application failed.",
        string log = "Application",
        int id = 1000,
        string provider = "Application Error",
        string level = "Error",
        DateTime? time = null) =>
        new()
        {
            TimeCreated = new DateTimeOffset(time ?? BaseUtc, TimeSpan.Zero),
            LogName = log,
            Id = id,
            Level = level,
            ProviderName = provider,
            Message = message,
        };

    // ---- Deduplication -----------------------------------------------------------------

    [Fact]
    public void Deduplicate_IdenticalEntries_CollapseWithCountAndKeepMostRecent()
    {
        var entries = new[]
        {
            Entry(time: BaseUtc.AddMinutes(-5)),
            Entry(time: BaseUtc), // most recent — this one must be kept
            Entry(time: BaseUtc.AddMinutes(-1)),
        };

        var result = EventLogFormatter.Deduplicate(entries);

        var single = Assert.Single(result);
        Assert.Equal(3, single.RepeatCount);
        Assert.Equal(new DateTimeOffset(BaseUtc, TimeSpan.Zero), single.TimeCreated);
    }

    [Fact]
    public void Deduplicate_DifferentIdProviderOrLog_DoNotCollapse()
    {
        var entries = new[]
        {
            Entry(),
            Entry(id: 1001),
            Entry(provider: "Service Control Manager"),
            Entry(log: "System"),
        };

        var result = EventLogFormatter.Deduplicate(entries);

        Assert.Equal(4, result.Count);
        Assert.All(result, e => Assert.Equal(1, e.RepeatCount));
    }

    [Fact]
    public void Deduplicate_MessagesSharingFirst200Chars_Collapse()
    {
        // Windows often appends varying details (timestamps, PIDs) past a common prefix.
        var prefix = new string('x', 250);
        var entries = new[]
        {
            Entry(prefix + " tail-A"),
            Entry(prefix + " tail-B"),
        };

        var result = EventLogFormatter.Deduplicate(entries);

        var single = Assert.Single(result);
        Assert.Equal(2, single.RepeatCount);
    }

    [Fact]
    public void Deduplicate_MessagesDifferingWithinFirst200Chars_DoNotCollapse()
    {
        var prefix = new string('x', 199);
        var entries = new[]
        {
            Entry(prefix + "A more text"),
            Entry(prefix + "B more text"),
        };

        var result = EventLogFormatter.Deduplicate(entries);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Deduplicate_MultilineAndWhitespaceVariants_Collapse()
    {
        var entries = new[]
        {
            Entry("The application   failed\n   at module X."),
            Entry("The application failed at module X."),
        };

        var result = EventLogFormatter.Deduplicate(entries);

        var single = Assert.Single(result);
        Assert.Equal(2, single.RepeatCount);
    }

    [Fact]
    public void Deduplicate_ResultIsOrderedNewestFirst()
    {
        var entries = new[]
        {
            Entry(id: 1, time: BaseUtc.AddMinutes(-10)),
            Entry(id: 2, time: BaseUtc),
            Entry(id: 3, time: BaseUtc.AddMinutes(-5)),
        };

        var result = EventLogFormatter.Deduplicate(entries);

        Assert.Equal(new[] { 2, 3, 1 }, result.Select(e => e.Id).ToArray());
    }

    // ---- Section formatting -------------------------------------------------------------

    [Fact]
    public void FormatSection_EmptyList_StatesNoEventsFound()
    {
        var result = EventLogFormatter.FormatSection([], maxChars: 4000);

        Assert.Contains("## Recent Windows events", result.Section);
        Assert.Contains("no events found", result.Section);
        Assert.Equal(0, result.EntriesIncluded);
        Assert.False(result.WasTruncated);
    }

    [Fact]
    public void FormatSection_SingleEntry_LineHasTimeLogLevelIdProviderAndMessage()
    {
        var entries = new[] { Entry(time: BaseUtc) };

        var result = EventLogFormatter.FormatSection(entries, maxChars: 4000);

        Assert.Contains("## Recent Windows events", result.Section);
        Assert.Contains("- [", result.Section);
        Assert.Contains("Application", result.Section);
        Assert.Contains("| Error |", result.Section);
        Assert.Contains("ID 1000", result.Section);
        Assert.Contains("Application Error", result.Section);
        Assert.Contains("The application failed.", result.Section);
        Assert.DoesNotContain("| 1x", result.Section); // no repeat suffix for a single entry
        Assert.Equal(1, result.EntriesIncluded);
        Assert.Equal(1, result.RawCount);
        Assert.False(result.WasTruncated);
    }

    [Fact]
    public void FormatSection_DeduplicatedEntry_ShowsRepeatCount()
    {
        var entries = new[] { Entry(), Entry(), Entry() };

        var result = EventLogFormatter.FormatSection(entries, maxChars: 4000);

        Assert.Contains("3x", result.Section);
        Assert.Equal(3, result.RawCount);
        Assert.Equal(1, result.EntriesAfterDedupe);
        Assert.Equal(1, result.EntriesIncluded);
    }

    [Fact]
    public void FormatSection_MoreThanMaxEntries_OmitsRestWithNote()
    {
        // 25 distinct events (unique IDs) — only MaxEntries may be listed.
        var entries = Enumerable.Range(1, EventLogFormatter.MaxEntries + 5)
            .Select(i => Entry(id: i, message: $"Event number {i} happened."))
            .ToList();

        var result = EventLogFormatter.FormatSection(entries, maxChars: 100_000);

        Assert.Equal(EventLogFormatter.MaxEntries, result.EntriesIncluded);
        Assert.True(result.WasTruncated);
        Assert.Contains("5 more event(s) omitted", result.Section);
    }

    [Fact]
    public void FormatSection_ExceedsCharBudget_StopsAndNotesOmission()
    {
        var entries = Enumerable.Range(1, 10)
            .Select(i => Entry(id: i, message: new string('m', 200) + $" event {i}"))
            .ToList();

        var result = EventLogFormatter.FormatSection(entries, maxChars: 600);

        Assert.True(result.WasTruncated);
        Assert.InRange(result.EntriesIncluded, 1, 9);
        Assert.Contains("omitted", result.Section);
    }

    [Fact]
    public void FormatSection_LargeMessage_IsCappedWithEllipsis()
    {
        var longMessage = new string('L', 1000);
        var entries = new[] { Entry(longMessage) };

        var result = EventLogFormatter.FormatSection(entries, maxChars: 100_000);

        Assert.Contains(new string('L', EventLogFormatter.MaxMessageChars) + "…", result.Section);
        Assert.DoesNotContain(new string('L', EventLogFormatter.MaxMessageChars + 1), result.Section);
        Assert.Equal(1, result.EntriesIncluded);
    }

    [Fact]
    public void FormatSection_MultilineMessage_WhitespaceIsCollapsed()
    {
        var entries = new[] { Entry("first   line\n\nsecond\tline") };

        var result = EventLogFormatter.FormatSection(entries, maxChars: 4000);

        Assert.Contains("first line second line", result.Section);
    }

    [Fact]
    public void FormatSection_WindowDescription_AppearsInHeader()
    {
        var result = EventLogFormatter.FormatSection([], maxChars: 4000, windowDescription: "last 45 minutes");

        Assert.Contains("Last 45 minutes", result.Section);
    }

    [Fact]
    public void FormatSection_TinyBudget_StillProducesHeaderAndNote()
    {
        var entries = new[] { Entry(), Entry(id: 2) };

        var result = EventLogFormatter.FormatSection(entries, maxChars: 1);

        Assert.Contains("## Recent Windows events", result.Section);
        Assert.Equal(0, result.EntriesIncluded);
        Assert.True(result.WasTruncated);
        Assert.Contains("2 more event(s) omitted", result.Section);
    }
}