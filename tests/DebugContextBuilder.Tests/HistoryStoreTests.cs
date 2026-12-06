using DebugContextBuilder.Core;

namespace DebugContextBuilder.Tests;

/// <summary>
/// Step 10 tests for <see cref="HistoryStore"/> (real SQLite, temp file per test) and
/// <see cref="SessionTitle"/> (pure).
/// </summary>
public sealed class HistoryStoreTests : IDisposable
{
    private readonly string _dbPath;

    public HistoryStoreTests()
    {
        var dir = Path.Combine(Path.GetTempPath(), "dcb-history-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _dbPath = Path.Combine(dir, "history.db");
    }

    public void Dispose()
    {
        try
        {
            var dir = Path.GetDirectoryName(_dbPath)!;
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch
        {
            // best effort cleanup only
        }
    }

    private static ChatMessage[] SampleMessages() =>
    [
        new(ChatRole.User, "System.InvalidOperationException: boom at line 3"),
        new(ChatRole.Assistant, "The fix is to update the driver.", "Thinking about the error..."),
        new(ChatRole.User, "And how do I verify?"),
        new(ChatRole.Assistant, "Run the app and check the log.", null),
    ];

    [Fact]
    public void Constructor_CreatesSchema_AndIsIdempotent()
    {
        _ = new HistoryStore(_dbPath); // first construction creates the file + schema
        Assert.True(File.Exists(_dbPath));

        var second = new HistoryStore(_dbPath); // must not throw on an existing database
        Assert.Empty(second.ListSessions());
    }

    [Fact]
    public void SaveSession_New_AssignsId_AndRoundTripsEverything()
    {
        var store = new HistoryStore(_dbPath);
        var created = new DateTime(2026, 12, 6, 10, 30, 0, DateTimeKind.Utc);
        var updated = created.AddMinutes(5);

        var saved = store.SaveSession(new ChatSession
        {
            Title = "boom at line 3",
            CreatedUtc = created,
            UpdatedUtc = updated,
            Model = "fake-model",
            Messages = SampleMessages(),
        });

        Assert.True(saved.Id > 0);

        var loaded = store.GetSession(saved.Id);
        Assert.NotNull(loaded);
        Assert.Equal(saved.Id, loaded.Id);
        Assert.Equal("boom at line 3", loaded.Title);
        Assert.Equal("fake-model", loaded.Model);
        Assert.Equal(created, loaded.CreatedUtc);
        Assert.Equal(updated, loaded.UpdatedUtc);

        var messages = loaded.Messages;
        Assert.Equal(4, messages.Count);
        Assert.Equal(ChatRole.User, messages[0].Role);
        Assert.Equal("System.InvalidOperationException: boom at line 3", messages[0].Content);
        Assert.Null(messages[0].Reasoning);
        Assert.Equal(ChatRole.Assistant, messages[1].Role);
        Assert.Equal("Thinking about the error...", messages[1].Reasoning);
        Assert.Equal("And how do I verify?", messages[2].Content);
        Assert.Null(messages[3].Reasoning);
    }

    [Fact]
    public void SaveSession_Update_ReplacesMessages_AndPreservesCreatedUtc()
    {
        var store = new HistoryStore(_dbPath);
        var created = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
        var first = store.SaveSession(new ChatSession
        {
            Title = "old title",
            CreatedUtc = created,
            UpdatedUtc = created,
            Model = "m1",
            Messages = [new ChatMessage(ChatRole.User, "first")],
        });

        var updated = created.AddHours(2);
        var saved = store.SaveSession(new ChatSession
        {
            Id = first.Id,
            Title = "new title",
            CreatedUtc = created, // caller may pass the old value; DB must keep it anyway
            UpdatedUtc = updated,
            Model = "m2",
            Messages =
            [
                new ChatMessage(ChatRole.User, "first"),
                new ChatMessage(ChatRole.Assistant, "second", "why"),
                new ChatMessage(ChatRole.User, "third"),
            ],
        });

        Assert.Equal(first.Id, saved.Id);

        var loaded = store.GetSession(first.Id);
        Assert.NotNull(loaded);
        Assert.Equal("new title", loaded.Title);
        Assert.Equal("m2", loaded.Model);
        Assert.Equal(created, loaded.CreatedUtc); // preserved, not overwritten
        Assert.Equal(updated, loaded.UpdatedUtc);
        Assert.Equal(3, loaded.Messages.Count);
        Assert.Equal("third", loaded.Messages[2].Content);
    }

    [Fact]
    public void ListSessions_OrdersByUpdatedDescending_WithMessageCounts()
    {
        var store = new HistoryStore(_dbPath);
        var t0 = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        var older = store.SaveSession(new ChatSession
        {
            Title = "older",
            CreatedUtc = t0,
            UpdatedUtc = t0,
            Model = "m",
            Messages = [new ChatMessage(ChatRole.User, "a"), new ChatMessage(ChatRole.User, "b")],
        });
        var newer = store.SaveSession(new ChatSession
        {
            Title = "newer",
            CreatedUtc = t0,
            UpdatedUtc = t0.AddDays(1),
            Model = "m",
            Messages = [new ChatMessage(ChatRole.User, "c")],
        });

        var list = store.ListSessions();
        Assert.Equal(2, list.Count);
        Assert.Equal(newer.Id, list[0].Id); // most recently updated first
        Assert.Equal(1, list[0].MessageCount);
        Assert.Equal(older.Id, list[1].Id);
        Assert.Equal(2, list[1].MessageCount);
        Assert.Equal("older", list[1].Title);
    }

    [Fact]
    public void GetSession_UnknownId_ReturnsNull()
    {
        var store = new HistoryStore(_dbPath);
        Assert.Null(store.GetSession(12345));
    }

    [Fact]
    public void DeleteSession_RemovesSession_AndCascadesMessages()
    {
        var store = new HistoryStore(_dbPath);
        var keep = store.SaveSession(new ChatSession
        {
            Title = "keep",
            Messages = [new ChatMessage(ChatRole.User, "stay")],
        });
        var drop = store.SaveSession(new ChatSession
        {
            Title = "drop",
            Messages = SampleMessages(),
        });

        store.DeleteSession(drop.Id);

        Assert.Null(store.GetSession(drop.Id));
        var kept = store.GetSession(keep.Id);
        Assert.NotNull(kept);
        Assert.Single(kept.Messages);
        Assert.Single(store.ListSessions());
    }

    [Fact]
    public void SaveSession_EmptyMessages_RoundTrips()
    {
        var store = new HistoryStore(_dbPath);
        var saved = store.SaveSession(new ChatSession { Title = "empty", Messages = [] });
        var loaded = store.GetSession(saved.Id);
        Assert.NotNull(loaded);
        Assert.Empty(loaded.Messages);
        Assert.Equal(0, store.ListSessions()[0].MessageCount);
    }

    [Fact]
    public void SaveSession_Unicode_AndLongContent_RoundTrips()
    {
        var store = new HistoryStore(_dbPath);
        var longText = new string('x', 50_000);
        var unicode = "Fehler: Datei nicht gefunden — ümlaut — 错误 — emoji ✅";
        var saved = store.SaveSession(new ChatSession
        {
            Title = unicode,
            Messages =
            [
                new ChatMessage(ChatRole.User, longText),
                new ChatMessage(ChatRole.Assistant, unicode, unicode),
            ],
        });

        var loaded = store.GetSession(saved.Id);
        Assert.NotNull(loaded);
        Assert.Equal(unicode, loaded.Title);
        Assert.Equal(longText, loaded.Messages[0].Content);
        Assert.Equal(unicode, loaded.Messages[1].Content);
        Assert.Equal(unicode, loaded.Messages[1].Reasoning);
    }

    [Fact]
    public void DeleteAllSessions_RemovesEverything()
    {
        var store = new HistoryStore(_dbPath);
        store.SaveSession(new ChatSession { Title = "one", Messages = [new ChatMessage(ChatRole.User, "a")] });
        store.SaveSession(new ChatSession { Title = "two", Messages = [new ChatMessage(ChatRole.User, "b")] });

        var deleted = store.DeleteAllSessions();

        Assert.Equal(2, deleted);
        Assert.Empty(store.ListSessions());
    }
}

/// <summary>Pure tests for <see cref="SessionTitle.FromPrompt"/>.</summary>
public sealed class SessionTitleTests
{
    [Fact]
    public void FromPrompt_RealPromptOutput_UsesTheErrorMessageLine()
    {
        // Integration-style: the title helper must agree with the real PromptBuilder format.
        var built = PromptBuilder.BuildFromText(
            "System.InvalidOperationException: marker boom at line 3", maxErrorChars: 4000);

        var title = SessionTitle.FromPrompt(built.Prompt);

        Assert.Equal("marker boom at line 3", title);
    }

    [Fact]
    public void FromPrompt_NoMessageLine_FallsBackToTypeLine()
    {
        var prompt = "instruction text\n\n## Detected error\n- Language: generic\n- Type: SomeException\n\n";
        Assert.Equal("SomeException", SessionTitle.FromPrompt(prompt));
    }

    [Fact]
    public void FromPrompt_NothingKnown_UsesFirstContentLine()
    {
        var prompt = "# Heading\n\n```csharp\ncode\n```\n\n- bullet\nReal first content line here.";
        Assert.Equal("Real first content line here.", SessionTitle.FromPrompt(prompt));
    }

    [Fact]
    public void FromPrompt_LongMessage_TruncatesWithEllipsis()
    {
        var longMessage = new string('y', 200);
        var prompt = $"- Message: {longMessage}\n";

        var title = SessionTitle.FromPrompt(prompt, maxLength: 30);

        Assert.Equal(30, title.Length);
        Assert.EndsWith("…", title, StringComparison.Ordinal);
        Assert.Equal(new string('y', 29) + "…", title);
    }

    [Fact]
    public void FromPrompt_CollapsesInternalWhitespace()
    {
        // A Message value is a single line in the prompt format; tabs/runs of spaces inside
        // it must collapse to single spaces.
        var prompt = "- Message:   too\t\tmany   spaces\there  ";
        Assert.Equal("too many spaces here", SessionTitle.FromPrompt(prompt));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("## Only a heading\n``` fence ```\n- bullet")]
    public void FromPrompt_NoUsableContent_ReturnsUntitled(string? prompt)
    {
        Assert.Equal(SessionTitle.Untitled, SessionTitle.FromPrompt(prompt));
    }

    [Fact]
    public void FromPrompt_TinyMaxLength_StillReturnsSomething()
    {
        var title = SessionTitle.FromPrompt("- Message: hello", maxLength: 1);
        Assert.False(string.IsNullOrWhiteSpace(title));
        Assert.True(title.Length <= 4); // guard clamps maxLength to 4
    }
}