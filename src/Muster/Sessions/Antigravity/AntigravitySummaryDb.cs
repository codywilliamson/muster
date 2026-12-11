using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Antigravity;

// reads conversation_summaries.db, re-querying only when the db or its wal changed on disk
sealed class AntigravitySummaryDb(string path, Func<bool> ownerRunning)
{
    const int MAX_ROWS = 200;
    const int BUSY_TIMEOUT_SECONDS = 1;
    const string QUERY = "SELECT * FROM conversation_summaries ORDER BY last_modified_time DESC LIMIT $limit";

    AntigravityRows _rows = AntigravityRows.Empty;
    (long, DateTime, long, DateTime)? _seen;

    public AntigravityRows Read()
    {
        try
        {
            var db = new FileInfo(path);
            if (!db.Exists)
            {
                _rows = AntigravityRows.Empty;
                _seen = null;
                return _rows;
            }

            var wal = new FileInfo(path + "-wal");
            var stamp = (db.Length, db.LastWriteTimeUtc, wal.Exists ? wal.Length : -1, wal.Exists ? wal.LastWriteTimeUtc : default);
            if (stamp == _seen)
            {
                return _rows;
            }

            _rows = Query();
            _seen = stamp;
        }
        catch (SqliteException)
        {
            // locked, not a db, or the table is gone. keep the last good rows and retry next scan
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return _rows;
    }

    AntigravityRows Query()
    {
        using var connection = ReadOnlySqlite.Open(path, ownerRunning());
        using var command = connection.CreateCommand();
        command.CommandTimeout = BUSY_TIMEOUT_SECONDS;
        command.CommandText = QUERY;
        command.Parameters.AddWithValue("$limit", MAX_ROWS);
        using var reader = command.ExecuteReader();
        return AntigravityRowReader.ReadAll(reader);
    }
}
