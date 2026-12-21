using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Antigravity;

// reads conversation_summaries.db, re-querying only when the db or its wal changed on disk
sealed class AntigravitySummaryDb(string path, Func<bool> ownerRunning)
{
    const int MAX_ROWS = 200;
    const int BUSY_TIMEOUT_SECONDS = 1;
    const string QUERY = "SELECT * FROM conversation_summaries ORDER BY last_modified_time DESC LIMIT $limit";

    static readonly AntigravityRows BROKEN = new([], Skipped: 1);

    AntigravityRows _rows = AntigravityRows.Empty;
    (long, DateTime, long, DateTime)? _seen;

    public AntigravityRows Read()
    {
        (long, DateTime, long, DateTime)? stamp = null;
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
            stamp = (db.Length, db.LastWriteTimeUtc, wal.Exists ? wal.Length : -1, wal.Exists ? wal.LastWriteTimeUtc : default);
            if (stamp == _seen)
            {
                return _rows;
            }

            _rows = Query();
            _seen = stamp;
        }
        catch (SqliteException error)
        {
            switch (SqliteFailure.Of(error))
            {
                case SqliteFailureKind.Transient:
                    // locked or busy: keep the last rows and count, and retry next scan
                    break;
                case SqliteFailureKind.Corrupt:
                    // one lost source of conversations, same as cursor and opencode. not retried until the file changes
                    _rows = BROKEN;
                    _seen = stamp;
                    break;
                default:
                    // a db without our table (an older build) has no conversations to lose
                    _rows = AntigravityRows.Empty;
                    _seen = stamp;
                    break;
            }
        }
        catch (IOException)
        {
            // a sharing violation: keep the last rows and count, and retry next scan
        }
        catch (UnauthorizedAccessException)
        {
            _rows = BROKEN;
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
