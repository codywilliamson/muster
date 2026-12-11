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
                    : new CursorComposer(header, LoadDetail(connection, header)));
            }

            return new CursorReadResult(CursorReadStatus.Ok, composers);
        }
        catch (SqliteException error)
        {
            return SqliteFailure.Of(error) switch
            {
                SqliteFailureKind.Transient => CursorReadResult.Failed(CursorReadStatus.Busy),
                SqliteFailureKind.Corrupt => CursorReadResult.Failed(CursorReadStatus.Broken),
                // a missing table is an older build: no sessions, nothing lost
                _ => CursorReadResult.Failed(CursorReadStatus.Ok),
            };
        }
        catch (UnauthorizedAccessException)
        {
            return CursorReadResult.Failed(CursorReadStatus.Broken);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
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

    // composer data and its newest bubbles. a broken value only loses the detail, the header still lists
    static CursorDetail? LoadDetail(SqliteConnection connection, CursorHeader header)
    {
        try
        {
            return ReadDetail(connection, header);
        }
        catch (SqliteException error) when (!SqliteFailure.IsTransient(error))
        {
            return null;
        }
    }

    static CursorDetail? ReadDetail(SqliteConnection connection, CursorHeader header)
    {
        var composer = CursorComposerJson.Parse(Value(connection, COMPOSER_KEY_PREFIX + header.Id));
        if (composer is null)
        {
            return null;
        }

        var bubbles = CursorTrail.From(Bubbles(connection, header.Id, composer.LastBubbleIds), header.UpdatedMs);
        return new CursorDetail(
            composer.Status, composer.Blocking, composer.Model, composer.ContextTokens, composer.ContextWindow, composer.BubbleCount,
            bubbles.Activity, bubbles.Steps, composer.UnfinishedRun, composer.CheckpointMs, composer.StateLength);
    }

    // one keyed query for a handful of bubbles, back in the order the ids came. a missing or oversized one is null
    static string?[] Bubbles(SqliteConnection connection, string composerId, IReadOnlyList<string> bubbleIds)
    {
        var values = new string?[bubbleIds.Count];
        if (values.Length == 0)
        {
            return values;
        }

        using var command = connection.CreateCommand();
        var names = new string[values.Length];
        var keys = new string[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            names[i] = $"$k{i}";
            keys[i] = $"{BUBBLE_KEY_PREFIX}{composerId}:{bubbleIds[i]}";
            command.Parameters.AddWithValue(names[i], keys[i]);
        }

        command.CommandText =
            $"SELECT key, CASE WHEN length(value) <= $max THEN CAST(value AS TEXT) END FROM cursorDiskKV WHERE key IN ({string.Join(',', names)})";
        command.Parameters.AddWithValue("$max", MAX_VALUE_BYTES);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var index = Array.IndexOf(keys, reader.GetString(0));
            if (index >= 0 && !reader.IsDBNull(1))
            {
                values[index] = reader.GetString(1);
            }
        }

        return values;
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
}
