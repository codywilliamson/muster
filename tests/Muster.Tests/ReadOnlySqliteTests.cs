using Muster.Sessions;
using Muster.Sessions.Antigravity;
using Muster.Sessions.Opencode;
using Muster.Tests.Antigravity;
using Muster.Tests.Opencode;

namespace Muster.Tests;

// reading an agent's db must never write next to it. a checkpointed db has no sidecars and must not get them back,
// and sidecars an exited app left behind must not be touched: only a running owner makes the plain open safe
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

        await AssertScanWritesNothing(db.DbPath, () => new OpencodeSessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions);
    }

    [Test]
    public async Task Antigravity_scan_of_a_checkpointed_wal_db_writes_nothing()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("c1", NOW.AddMinutes(-1));

        await AssertScanWritesNothing(db.FullPath, () => new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions);
    }

    [Test]
    public async Task Opencode_leftover_sidecars_with_opencode_closed_are_read_immutable_and_left_alone()
    {
        using var held = TempDir.Create();
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(held);
        db.Run("PRAGMA journal_mode=WAL");
        db.Session("in-db", NOW.AddMinutes(-10));
        using (db.Hold())
        {
            db.Session("in-wal", NOW.AddMinutes(-5));
            LeftoverSidecars.Copy(db.DbPath, Path.Combine(dir.Path, "opencode.db"));
        }

        var before = DirSnapshot.Of(dir.Path);

        var sessions = new OpencodeSessionSource(dir.Path, WINDOW, Owner.CLOSED).Scan(NOW).Sessions;

        await Assert.That(sessions.Select(s => s.Id)).IsEquivalentTo(["in-db"]);
        await Assert.That(DirSnapshot.Of(dir.Path)).IsEquivalentTo(before);
    }

    [Test]
    public async Task Opencode_running_is_read_live_including_the_wal()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Run("PRAGMA journal_mode=WAL");
        db.Session("in-db", NOW.AddMinutes(-10));
        using var writer = db.Hold();
        db.Session("in-wal", NOW.AddMinutes(-5));

        var sessions = new OpencodeSessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions;

        await Assert.That(sessions.Select(s => s.Id)).IsEquivalentTo(["in-wal", "in-db"]);
    }

    [Test]
    public async Task Antigravity_leftover_sidecars_with_antigravity_closed_are_read_immutable_and_left_alone()
    {
        using var held = TempDir.Create();
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(held).Row("in-db", NOW.AddMinutes(-10));
        using (db.Hold())
        {
            db.Row("in-wal", NOW.AddMinutes(-5));
            LeftoverSidecars.Copy(db.FullPath, Path.Combine(dir.Path, "conversation_summaries.db"));
        }

        var before = DirSnapshot.Of(dir.Path);

        var sessions = new AntigravitySessionSource(dir.Path, WINDOW, Owner.CLOSED).Scan(NOW).Sessions;

        await Assert.That(sessions.Select(s => s.Id)).IsEquivalentTo(["in-db"]);
        await Assert.That(DirSnapshot.Of(dir.Path)).IsEquivalentTo(before);
    }

    [Test]
    public async Task Antigravity_running_is_read_live_including_the_wal()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("in-db", NOW.AddMinutes(-10));
        using var writer = db.Hold();
        db.Row("in-wal", NOW.AddMinutes(-5));

        var sessions = new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions;

        await Assert.That(sessions.Select(s => s.Id)).IsEquivalentTo(["in-wal", "in-db"]);
    }

    [Test]
    public async Task Leftover_sidecars_open_immutable_unless_the_owner_runs()
    {
        using var held = TempDir.Create();
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(held);
        db.Run("PRAGMA journal_mode=WAL");
        db.Session("in-db", NOW.AddMinutes(-10));
        var path = Path.Combine(dir.Path, "opencode.db");
        using (db.Hold())
        {
            db.Session("in-wal", NOW.AddMinutes(-5));
            LeftoverSidecars.Copy(db.DbPath, path);
        }

        var before = DirSnapshot.Of(dir.Path);

        await Assert.That(CountSessions(path, ownerRunning: false)).IsEqualTo(1L);
        await Assert.That(DirSnapshot.Of(dir.Path)).IsEquivalentTo(before);
        await Assert.That(CountSessions(path, ownerRunning: true)).IsEqualTo(2L);
    }

    [Test]
    public async Task Wal_without_shm_opens_immutable_and_creates_no_shm_even_with_the_owner_running()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Run("PRAGMA journal_mode=WAL");
        db.Session("s1", NOW.AddMinutes(-1));
        File.WriteAllBytes(db.DbPath + "-wal", []);

        await Assert.That(CountSessions(db.DbPath, ownerRunning: true)).IsEqualTo(1L);
        await Assert.That(File.Exists(db.DbPath + "-shm")).IsFalse();
        await Assert.That(new FileInfo(db.DbPath + "-wal").Length).IsEqualTo(0L);
    }

    static object? CountSessions(string path, bool ownerRunning)
    {
        using var connection = ReadOnlySqlite.Open(path, ownerRunning);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM session";
        return command.ExecuteScalar();
    }

    static async Task AssertScanWritesNothing(string dbPath, Func<IReadOnlyList<SessionSnapshot>> scan)
    {
        await Assert.That(File.Exists(dbPath + "-wal")).IsFalse();
        await Assert.That(File.Exists(dbPath + "-shm")).IsFalse();
        var directory = Path.GetDirectoryName(dbPath)!;
        var before = DirSnapshot.Of(directory);

        var sessions = scan();

        await Assert.That(sessions.Count).IsEqualTo(1);
        await Assert.That(DirSnapshot.Of(directory)).IsEquivalentTo(before);
    }
}
