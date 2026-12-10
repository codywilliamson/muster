using Microsoft.Data.Sqlite;

namespace Muster.Sessions;

// opens an agent's sqlite db without ever writing next to it. a read-only open of a wal-mode db
// still creates -wal and -shm when they are missing, so unless the writer has both open we read
// with immutable=1, which takes no locks and touches no files
public static class ReadOnlySqlite
{
    const string WAL_SUFFIX = "-wal";
    const string SHM_SUFFIX = "-shm";
    const string IMMUTABLE_QUERY = "?immutable=1";

    public static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = WriterIsOpen(path) ? path : new Uri(Path.GetFullPath(path)).AbsoluteUri + IMMUTABLE_QUERY,
            Mode = SqliteOpenMode.ReadOnly,
            // a pooled connection would keep the file open between scans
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

    // a wal with no shm would make a plain open create the shm, so it reads immutable too and misses
    // rows not yet checkpointed: never writing wins over freshness
    static bool WriterIsOpen(string path) => File.Exists(path + WAL_SUFFIX) && File.Exists(path + SHM_SUFFIX);
}
