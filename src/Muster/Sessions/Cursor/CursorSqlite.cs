using Microsoft.Data.Sqlite;

namespace Muster.Sessions.Cursor;

// cursor can exit and leave state.vscdb-wal and -shm behind. a plain read-only open then runs wal recovery and
// rewrites the -shm (seen on a real machine), so while cursor is not running we read immutable: no locks, no
// file touched, at the cost of rows still in the wal. while it runs, ReadOnlySqlite reads live like the other sources
static class CursorSqlite
{
    const string IMMUTABLE_QUERY = "?immutable=1";

    public static SqliteConnection Open(string path, bool writerRunning) =>
        writerRunning ? ReadOnlySqlite.Open(path) : OpenImmutable(path);

    static SqliteConnection OpenImmutable(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = new Uri(Path.GetFullPath(path)).AbsoluteUri + IMMUTABLE_QUERY,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
