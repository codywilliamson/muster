using Microsoft.Data.Sqlite;

namespace Muster.Sessions;

// opens an agent's sqlite db without ever writing next to it. a read-only open of a wal-mode db creates -wal and -shm
// when they are missing, and when an app exited and left them behind it runs wal recovery and rewrites the -shm
// (seen with cursor closed on a real machine). so the plain open is only used while the owning app runs and has both
// sidecars open. otherwise immutable=1 takes no locks and touches no files, at a cost: with the app closed, rows still
// sitting in the wal are not seen until it runs again and checkpoints. never writing wins over freshness
public static class ReadOnlySqlite
{
    const string WAL_SUFFIX = "-wal";
    const string SHM_SUFFIX = "-shm";
    const string IMMUTABLE_QUERY = "?immutable=1";

    // ownerRunning: whether the app that writes this db is running right now (an OwnerProcess answer)
    public static SqliteConnection Open(string path, bool ownerRunning)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = ownerRunning && HasBothSidecars(path) ? path : new Uri(Path.GetFullPath(path)).AbsoluteUri + IMMUTABLE_QUERY,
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

    // a wal with no shm would make a plain open create the shm, so even a running owner needs both
    static bool HasBothSidecars(string path) => File.Exists(path + WAL_SUFFIX) && File.Exists(path + SHM_SUFFIX);
}
