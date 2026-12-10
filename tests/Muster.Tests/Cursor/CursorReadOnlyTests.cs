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
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Run("PRAGMA journal_mode=WAL");
        data.Add(new FakeComposer("in-db", Ago(10)));
        using var writer = data.Hold();
        data.Add(new FakeComposer("in-wal", Ago(5)));
        await Assert.That(File.Exists(data.DbPath + "-shm")).IsTrue();
        var before = Snapshot(data.Root);

        var snapshots = new CursorSessionSource(data.Root, WINDOW, cursorRunning: () => false).Scan(NOW);

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["in-db"]);
        await Assert.That(Snapshot(data.Root)).IsEquivalentTo(before);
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

        var snapshots = new CursorSessionSource(data.Root, WINDOW, cursorRunning: () => true).Scan(NOW);

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["in-wal", "in-db"]);
    }

    static async Task AssertScanWritesNothing(CursorUserData data)
    {
        await Assert.That(File.Exists(data.DbPath + "-wal")).IsFalse();
        await Assert.That(File.Exists(data.DbPath + "-shm")).IsFalse();
        var before = Snapshot(data.Root);
        var source = new CursorSessionSource(data.Root, WINDOW);

        await Assert.That(source.Scan(NOW).Count).IsEqualTo(1);
        source.Scan(NOW + TimeSpan.FromSeconds(1));

        await Assert.That(Snapshot(data.Root)).IsEquivalentTo(before);
    }

    // every file under the root with its bytes, so a new sidecar or a changed byte both show
    static List<string> Snapshot(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(root, f) + ":" + Convert.ToHexString(ReadShared(f)))
            .ToList();

    // a held writer has the db open, so read past its share mode
    static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
