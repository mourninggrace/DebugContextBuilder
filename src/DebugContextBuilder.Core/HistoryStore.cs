using Microsoft.Data.Sqlite;

namespace DebugContextBuilder.Core;

/// <summary>
/// Step 10: local chat history in SQLite (AGENTS.md: <c>Microsoft.Data.Sqlite</c> under
/// %LOCALAPPDATA%\DebugContextBuilder\). One database file (default
/// <see cref="AppPaths.GetHistoryFile"/>); short-lived connections per operation, so the
/// store is safe to use from the UI thread while nothing else touches it.
///
/// Schema: Sessions (id, title, created_utc, updated_utc, model) + Messages
/// (id, session_id FK ON DELETE CASCADE, role, content, reasoning, created_utc).
/// Messages keep insertion order via their rowid. Timestamps are ISO-8601 round-trip ("O")
/// UTC strings, which also sort correctly as text.
/// </summary>
public sealed class HistoryStore
{
    private readonly string _dbPath;

    public HistoryStore(string dbPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dbPath);
        _dbPath = dbPath;
        Initialize();
    }

    /// <summary>Creates the database folder, tables and indexes if they do not exist yet.</summary>
    public void Initialize()
    {
        var directory = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            PRAGMA foreign_keys = ON;
            CREATE TABLE IF NOT EXISTS Sessions (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                title       TEXT    NOT NULL,
                created_utc TEXT    NOT NULL,
                updated_utc TEXT    NOT NULL,
                model       TEXT    NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS Messages (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id  INTEGER NOT NULL REFERENCES Sessions(id) ON DELETE CASCADE,
                role        TEXT    NOT NULL,
                content     TEXT    NOT NULL,
                reasoning   TEXT    NULL,
                created_utc TEXT    NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Messages_SessionId ON Messages(session_id);
            """;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Inserts (<c>session.Id == 0</c>) or updates a session. Updating replaces the whole
    /// message list (delete + re-insert in one transaction) and refreshes title/model/
    /// updated_utc; created_utc is preserved. Returns the stored session with its id set.
    /// </summary>
    public ChatSession SaveSession(ChatSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        long id = session.Id;
        if (id == 0)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO Sessions (title, created_utc, updated_utc, model)
                VALUES ($title, $created, $updated, $model);
                SELECT last_insert_rowid();
                """;
            insert.Parameters.AddWithValue("$title", session.Title);
            insert.Parameters.AddWithValue("$created", FormatUtc(session.CreatedUtc));
            insert.Parameters.AddWithValue("$updated", FormatUtc(session.UpdatedUtc));
            insert.Parameters.AddWithValue("$model", session.Model);
            id = (long)insert.ExecuteScalar()!;
        }
        else
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText =
                """
                UPDATE Sessions
                SET title = $title, updated_utc = $updated, model = $model
                WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$title", session.Title);
            update.Parameters.AddWithValue("$updated", FormatUtc(session.UpdatedUtc));
            update.Parameters.AddWithValue("$model", session.Model);
            update.Parameters.AddWithValue("$id", id);
            update.ExecuteNonQuery();

            using var delete = connection.CreateCommand();
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM Messages WHERE session_id = $id;";
            delete.Parameters.AddWithValue("$id", id);
            delete.ExecuteNonQuery();
        }

        InsertMessages(connection, transaction, id, session.Messages);
        transaction.Commit();

        return new ChatSession
        {
            Id = id,
            Title = session.Title,
            CreatedUtc = session.CreatedUtc,
            UpdatedUtc = session.UpdatedUtc,
            Model = session.Model,
            Messages = session.Messages,
        };
    }

    /// <summary>All sessions, most recently updated first, with message counts.</summary>
    public IReadOnlyList<ChatSessionSummary> ListSessions()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT s.id, s.title, s.created_utc, s.updated_utc, s.model,
                   (SELECT COUNT(*) FROM Messages m WHERE m.session_id = s.id)
            FROM Sessions s
            ORDER BY s.updated_utc DESC, s.id DESC;
            """;

        var result = new List<ChatSessionSummary>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new ChatSessionSummary(
                reader.GetInt64(0),
                reader.GetString(1),
                ParseUtc(reader.GetString(2)),
                ParseUtc(reader.GetString(3)),
                reader.GetString(4),
                reader.GetInt32(5)));
        }

        return result;
    }

    /// <summary>The full session with its messages (oldest first), or null when not found.</summary>
    public ChatSession? GetSession(long id)
    {
        using var connection = OpenConnection();

        string? title = null;
        DateTime created = default;
        DateTime updated = default;
        string model = string.Empty;

        using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT title, created_utc, updated_utc, model FROM Sessions WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return null;
            }

            title = reader.GetString(0);
            created = ParseUtc(reader.GetString(1));
            updated = ParseUtc(reader.GetString(2));
            model = reader.GetString(3);
        }

        var messages = new List<ChatMessage>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT role, content, reasoning, created_utc
                FROM Messages
                WHERE session_id = $id
                ORDER BY id;
                """;
            command.Parameters.AddWithValue("$id", id);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                messages.Add(new ChatMessage(
                    ParseRole(reader.GetString(0)),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }
        }

        return new ChatSession
        {
            Id = id,
            Title = title ?? string.Empty,
            CreatedUtc = created,
            UpdatedUtc = updated,
            Model = model,
            Messages = messages,
        };
    }

    /// <summary>Deletes a session; its messages go with it (FK cascade).</summary>
    public void DeleteSession(long id)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Sessions WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    /// <summary>Deletes every session (and, via cascade, every message). Returns how many went.</summary>
    public int DeleteAllSessions()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Sessions;";
        return command.ExecuteNonQuery();
    }

    // ---- internals -------------------------------------------------------------------------

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection($"Data Source={_dbPath}");
        connection.Open();
        using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON;";
            pragma.ExecuteNonQuery();
        }

        return connection;
    }

    private static void InsertMessages(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long sessionId,
        IReadOnlyList<ChatMessage> messages)
    {
        foreach (var message in messages)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO Messages (session_id, role, content, reasoning, created_utc)
                VALUES ($session, $role, $content, $reasoning, $created);
                """;
            insert.Parameters.AddWithValue("$session", sessionId);
            insert.Parameters.AddWithValue("$role", message.RoleName);
            insert.Parameters.AddWithValue("$content", message.Content);
            insert.Parameters.AddWithValue(
                "$reasoning", (object?)message.Reasoning ?? DBNull.Value);
            insert.Parameters.AddWithValue("$created", FormatUtc(DateTime.UtcNow));
            insert.ExecuteNonQuery();
        }
    }

    private static string FormatUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc
            ? value.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
            : value.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);

    private static DateTime ParseUtc(string value) =>
        DateTime.Parse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind);

    private static ChatRole ParseRole(string value) => value switch
    {
        "system" => ChatRole.System,
        "assistant" => ChatRole.Assistant,
        _ => ChatRole.User,
    };
}