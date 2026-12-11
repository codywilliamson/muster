using Muster.Sessions;
using Muster.Sessions.Cursor;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

public class CursorFieldTests
{
    static IReadOnlyList<SessionSnapshot> Scan(Action<CursorUserData> arrange)
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        arrange(data);
        return new CursorSessionSource(data.Root, WINDOW, Owner.RUNNING).Scan(NOW).Sessions;
    }

    [Test]
    public async Task Fields_come_from_the_header_composer_and_workspace()
    {
        var snapshot = Scan(data =>
        {
            data.Folder("ws1", "file:///c%3A/work/demo%20app");
            data.Add(new FakeComposer("c1", Ago(5))
            {
                Name = "fix the parser",
                Model = "demo-model",
                Branch = "feat/parser",
                ContextUsed = 1200,
                ContextLimit = 200000,
            });
        }).Single();

        await Assert.That(snapshot.Id).IsEqualTo("c1");
        await Assert.That(snapshot.Title).IsEqualTo("fix the parser");
        await Assert.That(snapshot.Cwd).IsEqualTo(@"c:\work\demo app");
        await Assert.That(snapshot.Project).IsEqualTo("demo app");
        await Assert.That(snapshot.Branch).IsEqualTo("feat/parser");
        await Assert.That(snapshot.Model).IsEqualTo("demo-model");
        await Assert.That(snapshot.ContextTokens).IsEqualTo(1200L);
        await Assert.That(snapshot.ContextWindow).IsEqualTo(200000L);
        await Assert.That(snapshot.Entrypoint).IsEqualTo("ide");
        await Assert.That(snapshot.Pid).IsNull();
        await Assert.That(snapshot.StartedAt).IsEqualTo(Ago(65));
        await Assert.That(snapshot.LastActivityAt).IsEqualTo(Ago(5));
    }

    [Test]
    public async Task Posix_and_remote_folders_keep_their_path()
    {
        var snapshots = Scan(data =>
        {
            data.Folder("ws1", "file:///home/dev/tool");
            data.Folder("ws2", "vscode-remote://wsl%2Bdemo/home/dev/remote-tool");
            data.Add(new FakeComposer("c1", Ago(5)) { Workspace = "ws1" });
            data.Add(new FakeComposer("c2", Ago(6)) { Workspace = "ws2" });
        });

        await Assert.That(snapshots.Single(s => s.Id == "c1").Cwd).IsEqualTo("/home/dev/tool");
        await Assert.That(snapshots.Single(s => s.Id == "c2").Project).IsEqualTo("remote-tool");
    }

    [Test]
    public async Task Code_workspace_file_maps_to_its_folder()
    {
        var snapshot = Scan(data =>
        {
            data.Workspace("ws1", """{"workspace":"file:///home/dev/multi/demo.code-workspace"}""");
            data.Add(new FakeComposer("c1", Ago(5)));
        }).Single();

        await Assert.That(snapshot.Cwd).IsEqualTo("/home/dev/multi");
        await Assert.That(snapshot.Project).IsEqualTo("multi");
    }

    [Test]
    public async Task Unknown_workspace_and_no_name_gives_empty_cwd_and_a_placeholder_title()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5)) { Workspace = "empty-window", Name = null })).Single();

        await Assert.That(snapshot.Cwd).IsEqualTo("");
        await Assert.That(snapshot.Project).IsEqualTo("");
        await Assert.That(snapshot.Title).IsEqualTo(CursorSnapshotBuilder.UNTITLED);
    }

    [Test]
    public async Task No_name_falls_back_to_the_project()
    {
        var snapshot = Scan(data =>
        {
            data.Folder("ws1", "file:///home/dev/tool");
            data.Add(new FakeComposer("c1", Ago(5)) { Name = "  " });
        }).Single();

        await Assert.That(snapshot.Title).IsEqualTo("tool");
    }

    [Test]
    public async Task Title_is_one_clean_line()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5)) { Name = "line one\n\u202Eline two\u0007" })).Single();

        await Assert.That(snapshot.Title).IsEqualTo("line one line two");
    }

    [Test]
    public async Task Shell_tool_call_is_the_activity()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5))
        {
            Status = "generating",
            Bubbles = [FakeBubble.User("run tests"), FakeBubble.ToolCall("run_terminal_cmd", """{"command":"dotnet test","is_background":false}""")],
        })).Single();

        await Assert.That(snapshot.Activity).IsEqualTo("run_terminal_cmd: dotnet test");
    }

    [Test]
    public async Task File_tool_call_shows_the_file_name_only()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5))
        {
            Bubbles = [FakeBubble.ToolCall("search_replace", """{"file_path":"/work/demo/src/Parser.cs","old_string":"a","new_string":"b"}""")],
        })).Single();

        await Assert.That(snapshot.Activity).IsEqualTo("search_replace: Parser.cs");
    }

    [Test]
    public async Task Reply_text_is_the_activity_cut_to_the_max_length()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5))
        {
            Bubbles = [FakeBubble.User("hi"), FakeBubble.Reply("done.\n" + new string('x', 200))],
        })).Single();

        await Assert.That(snapshot.Activity!.Length).IsEqualTo(SessionSnapshot.ACTIVITY_MAX_LENGTH);
        await Assert.That(snapshot.Activity).StartsWith("done. xxx");
    }

    [Test]
    public async Task Tool_call_with_bad_args_still_names_the_tool()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5))
        {
            Bubbles = [FakeBubble.ToolCall("read_file", "{not json")],
        })).Single();

        await Assert.That(snapshot.Activity).IsEqualTo("read_file");
    }

    [Test]
    public async Task No_bubbles_means_no_activity()
    {
        var snapshot = Scan(data => data.Add(new FakeComposer("c1", Ago(5)))).Single();

        await Assert.That(snapshot.Activity).IsNull();
        await Assert.That(snapshot.ContextTokens).IsNull();
    }

    [Test]
    public async Task Only_composers_updated_inside_the_window_are_listed_newest_first()
    {
        var snapshots = Scan(data =>
        {
            data.Add(new FakeComposer("old", Ago(WINDOW + TimeSpan.FromMinutes(1))));
            data.Add(new FakeComposer("mid", Ago(600)));
            data.Add(new FakeComposer("new", Ago(10)));
        });

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["new", "mid"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Drafts_and_archived_composers_are_skipped()
    {
        var snapshots = Scan(data =>
        {
            data.Add(new FakeComposer("draft", Ago(10)) { Draft = true });
            data.Add(new FakeComposer("archived", Ago(10)) { Archived = true });
            data.Add(new FakeComposer("real", Ago(10)));
        });

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["real"]);
    }
}
