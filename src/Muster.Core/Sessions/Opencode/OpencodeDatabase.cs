using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Opencode;

// opens opencode.db without writing next to it and loads the sessions inside the window
sealed class OpencodeDatabase(string path, Func<bool> ownerRunning)
{
    const int MAX_SESSIONS = 300;
    const int BUSY_TIMEOUT_MS = 250;
    const long MS_PER_MINUTE = 60_000;

    public OpencodeReadResult Read(DateTimeOffset now, TimeSpan window, IReadOnlyDictionary<string, OpencodeSessionData> cache)
    {
        try
        {
            using var connection = Open();
            var cutoffMs = (now - window).ToUnixTimeMilliseconds();
            var pulseFromMs = now.ToUnixTimeMilliseconds() - SessionSnapshot.PULSE_MINUTES * MS_PER_MINUTE;
            var branches = ReadBranches(connection, cutoffMs);
            var sessions = new List<OpencodeSessionData>();
            foreach (var row in ReadSessions(connection, cutoffMs))
            {
                var branch = branches.GetValueOrDefault(row.Id);
                sessions.Add(cache.TryGetValue(row.Id, out var cached) && cached.Row.UpdatedMs == row.UpdatedMs && !cached.Turn.InProgress
                    ? cached with { Row = row, Branch = branch }
                    : Load(connection, row, branch, pulseFromMs));
            }

            return new OpencodeReadResult(OpencodeReadStatus.Ok, sessions);
        }
        catch (SqliteException error)
        {
            return SqliteFailure.Of(error) switch
            {
                SqliteFailureKind.Transient => OpencodeReadResult.Failed(OpencodeReadStatus.Busy),
                SqliteFailureKind.Corrupt => OpencodeReadResult.Failed(OpencodeReadStatus.Broken),
                // a missing table is an older build: no sessions, nothing lost
                _ => OpencodeReadResult.Failed(OpencodeReadStatus.Ok),
            };
        }
        catch (UnauthorizedAccessException)
        {
            return OpencodeReadResult.Failed(OpencodeReadStatus.Broken);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            return OpencodeReadResult.Failed(OpencodeReadStatus.Busy);
        }
    }

    SqliteConnection Open()
    {
        var connection = ReadOnlySqlite.Open(path, ownerRunning());
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA busy_timeout = {BUSY_TIMEOUT_MS}";
        command.ExecuteNonQuery();
        return connection;
    }

    // a broken turn query (older schema) still lists the session, just without detail
    static OpencodeSessionData Load(SqliteConnection connection, OpencodeSessionRow row, string? branch, long pulseFromMs)
    {
        try
        {
            var messages = OpencodeTurnReader.ReadMessages(connection, row.Id);
            return new OpencodeSessionData(
                row,
                branch,
                OpencodeTurnReader.ReadTurn(connection, row, messages),
                OpencodeTurnReader.ReadPartTimes(connection, row.Id, pulseFromMs),
                OpencodeTrailReader.Read(connection, messages));
        }
        catch (SqliteException error) when (!SqliteFailure.IsTransient(error))
        {
            return new OpencodeSessionData(row, branch, OpencodeTurn.Empty(row.UpdatedMs), [], []);
        }
    }

    static List<OpencodeSessionRow> ReadSessions(SqliteConnection connection, long cutoffMs)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, parent_id, directory, title, time_created, time_updated FROM session
            WHERE time_updated >= $cutoff ORDER BY time_updated DESC LIMIT $limit
            """;
        command.Parameters.AddWithValue("$cutoff", cutoffMs);
        command.Parameters.AddWithValue("$limit", MAX_SESSIONS);
        var rows = new List<OpencodeSessionRow>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new OpencodeSessionRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? "" : reader.GetString(2),
                reader.IsDBNull(3) ? "" : reader.GetString(3),
                reader.GetInt64(4),
                reader.GetInt64(5)));
        }

        return rows;
    }

    // only sessions that live in a workspace have a stored branch. optional, so any failure just means no branches
    static Dictionary<string, string> ReadBranches(SqliteConnection connection, long cutoffMs)
    {
        var branches = new Dictionary<string, string>();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT s.id, w.branch FROM session s JOIN workspace w ON w.id = s.workspace_id
                WHERE s.time_updated >= $cutoff AND w.branch IS NOT NULL AND w.branch <> ''
                """;
            command.Parameters.AddWithValue("$cutoff", cutoffMs);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                branches[reader.GetString(0)] = reader.GetString(1);
            }
        }
        catch (SqliteException error) when (!SqliteFailure.IsTransient(error))
        {
            branches.Clear();
        }

        return branches;
    }
}
