using Muster.Sessions;
using Muster.Sessions.Cursor;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

public class CursorScanTests
{
    static CursorSessionSource Source(CursorUserData data) => new(data.Root, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Missing_user_data_directory_gives_an_empty_list()
    {
        using var dir = TempDir.Create();

        await Assert.That(new CursorSessionSource(Path.Combine(dir.Path, "nope"), WINDOW, Owner.RUNNING).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Missing_db_does_not_create_one()
    {
        using var dir = TempDir.Create();
        var dbPath = Path.Combine(dir.Path, "User", "globalStorage", "state.vscdb");

        await Assert.That(new CursorSessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions).IsEmpty();
        await Assert.That(File.Exists(dbPath)).IsFalse();
        await Assert.That(Directory.Exists(Path.GetDirectoryName(dbPath))).IsFalse();
    }

    [Test]
    public async Task File_that_is_not_a_database_gives_an_empty_list()
    {
        using var dir = TempDir.Create();
        dir.Write(Path.Combine("User", "globalStorage", "state.vscdb"), "this is not sqlite, just text that is long enough to look like a file");

        await Assert.That(new CursorSessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Older_cursor_without_the_headers_table_gives_an_empty_list()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir, "CREATE TABLE ItemTable (key TEXT UNIQUE ON CONFLICT REPLACE, value BLOB);");

        await Assert.That(Source(data).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Garbage_header_json_drops_that_composer_only()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("good", Ago(5)));
        data.Run("INSERT INTO composerHeaders (composerId, workspaceId, createdAt, lastUpdatedAt, isArchived, isSubagent, recency, subagentTypeName, value) VALUES ('bad', 'ws1', 1, $a, 0, 0, $a, '', '{broken')",
            CursorUserData.Ms(Ago(4)));

        await Assert.That(Source(data).Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
    }

    [Test]
    public async Task Garbage_composer_data_still_lists_the_session_idle_without_detail()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(5)) { Name = "kept", ComposerData = "{not json" });

        var snapshot = Source(data).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.Title).IsEqualTo("kept");
        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.Model).IsNull();
    }

    [Test]
    public async Task Missing_composer_data_falls_back_to_the_header_run_marker()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(5)) { Status = "generating" });
        data.Run("DELETE FROM cursorDiskKV");

        await Assert.That(Source(data).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Rows_added_between_scans_show_up()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(50)));
        var source = Source(data);
        await Assert.That(source.Scan(NOW).Sessions.Count).IsEqualTo(1);

        data.Add(new FakeComposer("c2", Ago(5)) { Status = "generating" });
        var second = source.Scan(NOW).Sessions;

        await Assert.That(second.Select(s => s.Id)).IsEquivalentTo(["c2", "c1"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(second[0].State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Unchanged_db_is_not_queried_again()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(5)) { Name = "cached" });
        var source = Source(data);
        var first = source.Scan(NOW).Sessions;

        // same length and mtime, different bytes: a source that queried again would find no database at all
        var info = new FileInfo(data.DbPath);
        var (length, written) = (info.Length, info.LastWriteTimeUtc);
        File.WriteAllBytes(data.DbPath, new byte[length]);
        File.SetLastWriteTimeUtc(data.DbPath, written);
        var second = source.Scan(NOW + TimeSpan.FromSeconds(1)).Sessions;

        await Assert.That(second.Select(s => s.Title)).IsEquivalentTo(first.Select(s => s.Title));
        await Assert.That(second.Single().Title).IsEqualTo("cached");
    }

    [Test]
    public async Task Window_still_applies_to_a_cached_answer()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(5)));
        var source = Source(data);
        await Assert.That(source.Scan(NOW).Sessions.Count).IsEqualTo(1);

        await Assert.That(source.Scan(NOW + WINDOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Bubbles_added_between_scans_land_in_the_pulse()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(60)) { Status = "generating", Bubbles = [FakeBubble.User("go")] });
        var source = Source(data);
        var first = source.Scan(NOW).Sessions.Single();
        data.Run("DELETE FROM composerHeaders");
        data.Run("DELETE FROM cursorDiskKV");
        data.Add(new FakeComposer("c1", Ago(1))
        {
            Status = "generating",
            Bubbles = [FakeBubble.User("go"), FakeBubble.Reply("a"), FakeBubble.ToolCall("read_file", """{"target_file":"a.cs"}""")],
        });

        var second = source.Scan(NOW).Sessions.Single();

        await Assert.That(first.Pulse.Sum()).IsEqualTo(0);
        await Assert.That(second.Pulse.Count).IsEqualTo(SessionSnapshot.PULSE_MINUTES);
        await Assert.That(second.Pulse[^1]).IsEqualTo(2);
    }
}
