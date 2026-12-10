using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Cursor;

// reads cursor's global state.vscdb with bounded, keyed queries. the db can be hundreds of mb, so it never
// scans cursorDiskKV: headers come from the small indexed composerHeaders table, detail from exact keys
sealed class CursorDatabase(string path, Func<bool> ownerRunning)
{
    const int MAX_COMPOSERS = 300;
    // a composerData value past this is skipped rather than parsed every scan
    const long MAX_VALUE_BYTES = 8 * 1024 * 1024;
    const int BUSY_TIMEOUT_MS = 250;
    const string COMPOSER_KEY_PREFIX = "composerData:";
    const string BUBBLE_KEY_PREFIX = "bubbleId:";
    // sqlite primary codes: busy, locked, cantopen
    static readonly int[] TRANSIENT_CODES = [5, 6, 14];
    const int PRIMARY_CODE_MASK = 0xFF;

    public CursorReadResult Read(long cutoffMs, IReadOnlyDictionary<string, CursorComposer> cache)
    {
        try
        {
            using var connection = Open();
            var composers = new List<CursorComposer>();
            foreach (var header in ReadHeaders(connection, cutoffMs))
            {
                composers.Add(cache.TryGetValue(header.Id, out var cached) && IsFresh(cached, header)
                    ? cached with { Header = header }
                    : new CursorComposer(header, LoadDetail(connection, header.Id)));
            }

            return new CursorReadResult(CursorReadStatus.Ok, composers);
        }
        catch (SqliteException error)
        {
            return CursorReadResult.Failed(IsTransient(error) ? CursorReadStatus.Busy : CursorReadStatus.Broken);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return CursorReadResult.Failed(CursorReadStatus.Busy);
        }
    }

    // a running or blocked turn can flip status without a new lastUpdatedAt, so only settled ones reuse their detail
    static bool IsFresh(CursorComposer cached, CursorHeader header) =>
        cached.Header.UpdatedMs == header.UpdatedMs && !cached.Generating && !cached.Blocking && !header.Generating && !header.Blocking;

    SqliteConnection Open()
    {
        var connection = ReadOnlySqlite.Open(path, ownerRunning());
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA busy_timeout = {BUSY_TIMEOUT_MS}";
        command.ExecuteNonQuery();
        return connection;
    }

    static List<CursorHeader> ReadHeaders(SqliteConnection connection, long cutoffMs)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT composerId, workspaceId, createdAt, lastUpdatedAt, subagentTypeName, value FROM composerHeaders
            WHERE recency >= $cutoff AND IFNULL(isArchived, 0) = 0 ORDER BY recency DESC LIMIT $limit
            """;
        command.Parameters.AddWithValue("$cutoff", cutoffMs);
        command.Parameters.AddWithValue("$limit", MAX_COMPOSERS);
        var headers = new List<CursorHeader>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (reader.IsDBNull(0))
            {
                continue;
            }

            var header = CursorHeaderJson.Parse(
                reader.GetString(0),
                StringOrNull(reader, 1),
                LongOrNull(reader, 2),
                LongOrNull(reader, 3),
                StringOrNull(reader, 4),
                StringOrNull(reader, 5));
            // a draft is a new chat nobody sent yet: not a session
            if (header is { IsDraft: false })
            {
                headers.Add(header);
            }
        }

        return headers;
    }

    // composer data and its newest bubble. a broken value only loses the detail, the header still lists
    static CursorDetail? LoadDetail(SqliteConnection connection, string id)
    {
        try
        {
            return ReadDetail(connection, id);
        }
        catch (SqliteException error) when (!IsTransient(error))
        {
            return null;
        }
    }

    static CursorDetail? ReadDetail(SqliteConnection connection, string id)
    {
        var composer = CursorComposerJson.Parse(Value(connection, COMPOSER_KEY_PREFIX + id));
        if (composer is null)
        {
            return null;
        }

        var activity = composer.LastBubbleId is { } bubble
            ? CursorActivityText.FromBubble(Value(connection, $"{BUBBLE_KEY_PREFIX}{id}:{bubble}"))
            : null;
        return new CursorDetail(
            composer.Status, composer.Blocking, composer.Model, composer.ContextTokens, composer.ContextWindow, composer.BubbleCount, activity);
    }

    static string? Value(SqliteConnection connection, string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT CASE WHEN length(value) <= $max THEN CAST(value AS TEXT) END FROM cursorDiskKV WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$max", MAX_VALUE_BYTES);
        return command.ExecuteScalar() as string;
    }

    static string? StringOrNull(SqliteDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : Convert.ToString(reader.GetValue(column), System.Globalization.CultureInfo.InvariantCulture);

    static long? LongOrNull(SqliteDataReader reader, int column) =>
        !reader.IsDBNull(column) && reader.GetValue(column) is long value ? value : null;

    static bool IsTransient(SqliteException error) =>
        TRANSIENT_CODES.Contains(error.SqliteErrorCode & PRIMARY_CODE_MASK);
}
