using Muster.Sessions.Cursor;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

// cursor's state.vscdb is wal-mode. scanning must never create sidecars or change a byte under cursor's dirs
public class CursorReadOnlyTests
{
    [Test]
    public async Task Scan_of_a_checkpointed_wal_db_writes_nothing()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Run("PRAGMA journal_mode=WAL");
        data.Folder("ws1", "file:///home/dev/tool");
        data.Add(new FakeComposer("c1", Ago(5)) { Bubbles = [FakeBubble.Reply("hi")] });

        await AssertScanWritesNothing(data);
    }

    [Test]
    public async Task Scan_of_a_rollback_journal_db_writes_nothing()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(5)));

        await AssertScanWritesNothing(data);
    }

    [Test]
    public async Task Leftover_sidecars_with_cursor_closed_are_read_immutable_and_left_alone()
    {
        using var held = TempDir.Create();
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(held);
        data.Run("PRAGMA journal_mode=WAL");
        data.Add(new FakeComposer("in-db", Ago(10)));
        using (data.Hold())
        {
            data.Add(new FakeComposer("in-wal", Ago(5)));
            LeftoverSidecars.Copy(data.DbPath, CursorUserData.DbPathUnder(dir.Path));
        }

        var before = DirSnapshot.Of(dir.Path);

        var snapshots = new CursorSessionSource(dir.Path, WINDOW, Owner.CLOSED).Scan(NOW).Sessions;

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["in-db"]);
        await Assert.That(DirSnapshot.Of(dir.Path)).IsEquivalentTo(before);
    }

    [Test]
    public async Task Running_cursor_is_read_live_including_the_wal()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Run("PRAGMA journal_mode=WAL");
        data.Add(new FakeComposer("in-db", Ago(10)));
        using var writer = data.Hold();
        data.Add(new FakeComposer("in-wal", Ago(5)));

        var snapshots = new CursorSessionSource(data.Root, WINDOW, Owner.RUNNING).Scan(NOW).Sessions;

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["in-wal", "in-db"]);
    }

    static async Task AssertScanWritesNothing(CursorUserData data)
    {
        await Assert.That(File.Exists(data.DbPath + "-wal")).IsFalse();
        await Assert.That(File.Exists(data.DbPath + "-shm")).IsFalse();
        var before = DirSnapshot.Of(data.Root);
        var source = new CursorSessionSource(data.Root, WINDOW, Owner.RUNNING);

        await Assert.That(source.Scan(NOW).Sessions.Count).IsEqualTo(1);
        source.Scan(NOW + TimeSpan.FromSeconds(1));

        await Assert.That(DirSnapshot.Of(data.Root)).IsEquivalentTo(before);
    }
}
