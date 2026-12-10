using Muster.Sessions;
using Muster.Sessions.Antigravity;
using Muster.Sessions.Opencode;
using Muster.Tests.Antigravity;
using Muster.Tests.Opencode;

namespace Muster.Tests;

// a wal-mode db whose writer exited cleanly has no sidecars, and reading it must not bring them back
public class ReadOnlySqliteTests
{
    static readonly DateTimeOffset NOW = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    static readonly TimeSpan WINDOW = TimeSpan.FromHours(6);

    [Test]
    public async Task Opencode_scan_of_a_checkpointed_wal_db_writes_nothing()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Run("PRAGMA journal_mode=WAL");
        db.Session("s1", NOW.AddMinutes(-1));

        await AssertScanWritesNothing(db.DbPath, () => new OpencodeSessionSource(dir.Path, WINDOW).Scan(NOW));
    }

    [Test]
    public async Task Antigravity_scan_of_a_checkpointed_wal_db_writes_nothing()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("c1", NOW.AddMinutes(-1));

        await AssertScanWritesNothing(db.FullPath, () => new AntigravitySessionSource(dir.Path, WINDOW).Scan(NOW));
    }

    [Test]
    public async Task Wal_without_shm_opens_immutable_and_creates_no_shm()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Run("PRAGMA journal_mode=WAL");
        db.Session("s1", NOW.AddMinutes(-1));
        File.WriteAllBytes(db.DbPath + "-wal", []);

        using (var connection = ReadOnlySqlite.Open(db.DbPath))
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT count(*) FROM session";
            await Assert.That(command.ExecuteScalar()).IsEqualTo(1L);
        }

        await Assert.That(File.Exists(db.DbPath + "-shm")).IsFalse();
        await Assert.That(new FileInfo(db.DbPath + "-wal").Length).IsEqualTo(0L);
    }

    static async Task AssertScanWritesNothing(string dbPath, Func<IReadOnlyList<SessionSnapshot>> scan)
    {
        await Assert.That(File.Exists(dbPath + "-wal")).IsFalse();
        await Assert.That(File.Exists(dbPath + "-shm")).IsFalse();
        var before = File.ReadAllBytes(dbPath);

        var sessions = scan();

        await Assert.That(sessions.Count).IsEqualTo(1);
        await Assert.That(File.Exists(dbPath + "-wal")).IsFalse();
        await Assert.That(File.Exists(dbPath + "-shm")).IsFalse();
        await Assert.That(File.ReadAllBytes(dbPath).SequenceEqual(before)).IsTrue();
    }
}
