using Muster.Sessions;
using Muster.Sessions.Opencode;
using static Muster.Tests.Opencode.OpencodeTestClock;

namespace Muster.Tests.Opencode;

public class OpencodeActivityTests
{
    static string? ActivityOf(Action<OpencodeDb, string> fill)
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        var reply = db.Assistant("s1", Ago(5), completed: null);
        fill(db, reply);
        return new OpencodeSessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single().Activity;
    }

    [Test]
    public async Task Bash_shows_the_command()
    {
        var activity = ActivityOf((db, reply) => db.ToolPart("s1", reply, Ago(5), "bash", "running", """{"command":"pnpm test"}"""));

        await Assert.That(activity).IsEqualTo("bash: pnpm test");
    }

    [Test]
    public async Task File_tools_show_the_file_name_only()
    {
        var posix = ActivityOf((db, reply) => db.ToolPart("s1", reply, Ago(5), "edit", "completed", """{"filePath":"/work/demo/src/sender.ts"}"""));
        var windows = ActivityOf((db, reply) => db.ToolPart("s1", reply, Ago(5), "read", "completed", """{"filePath":"C:\\work\\demo\\a.cs"}"""));

        await Assert.That(posix).IsEqualTo("edit: sender.ts");
        await Assert.That(windows).IsEqualTo("read: a.cs");
    }

    [Test]
    public async Task Tool_without_known_arguments_shows_just_its_name()
    {
        var activity = ActivityOf((db, reply) => db.ToolPart("s1", reply, Ago(5), "todowrite", "running", """{"todos":[]}"""));

        await Assert.That(activity).IsEqualTo("todowrite");
    }

    [Test]
    public async Task Long_commands_are_cut_to_the_limit_with_an_ellipsis()
    {
        var command = string.Join(' ', Enumerable.Repeat("word", 40));
        var activity = ActivityOf((db, reply) => db.ToolPart("s1", reply, Ago(5), "bash", "running", $$"""{"command":"{{command}}"}"""));

        await Assert.That(activity!.Length).IsEqualTo(SessionSnapshot.ACTIVITY_MAX_LENGTH);
        await Assert.That(activity).EndsWith("...");
    }

    [Test]
    public async Task Newest_tool_part_wins_over_older_ones()
    {
        var activity = ActivityOf((db, reply) =>
        {
            db.ToolPart("s1", reply, Ago(9), "read", "completed", """{"filePath":"/x/old.ts"}""");
            db.ToolPart("s1", reply, Ago(4), "grep", "running", """{"pattern":"TODO"}""");
        });

        await Assert.That(activity).IsEqualTo("grep: TODO");
    }

    [Test]
    public async Task Reply_text_is_collapsed_to_one_line_when_it_is_the_newest_part()
    {
        var activity = ActivityOf((db, reply) =>
        {
            db.ToolPart("s1", reply, Ago(9), "read", "completed", """{"filePath":"/x/old.ts"}""");
            db.TextPart("s1", reply, Ago(4), "All done.\\n\\nTests   pass.");
        });

        await Assert.That(activity).IsEqualTo("All done. Tests pass.");
    }

    [Test]
    public async Task Idle_session_with_no_parts_has_no_activity()
    {
        var activity = ActivityOf((_, _) => { });

        await Assert.That(activity).IsNull();
    }

    [Test]
    public async Task Bad_json_in_a_part_is_skipped()
    {
        var activity = ActivityOf((db, reply) =>
        {
            db.ToolPart("s1", reply, Ago(9), "bash", "completed", """{"command":"ls"}""");
            db.Part("s1", reply, Ago(4), "{not json");
        });

        await Assert.That(activity).IsEqualTo("bash: ls");
    }
}
