using Muster.Sessions;
using Muster.Sessions.Grok;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokScanTests
{
    static GrokSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    [Test]
    public async Task Missing_grok_directory_gives_an_empty_list()
    {
        using var dir = TempDir.Create();

        await Assert.That(new GrokSessionSource(Path.Combine(dir.Path, "nope"), WINDOW).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Sessions_outside_the_active_window_are_not_listed()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "fresh").Summary(Ago(3600)).Touch(Ago(60));
        new GrokSessionDir(dir, "stale").Summary(Ago(TimeSpan.FromHours(9))).Touch(Ago(TimeSpan.FromHours(7)));

        var ids = Source(dir).Scan(NOW).Sessions.Select(s => s.Id).ToList();

        await Assert.That(ids).IsEquivalentTo(["fresh"]);
    }

    [Test]
    public async Task Sessions_in_different_cwds_are_all_found()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "a", cwd: "/work/one").Summary(Ago(300)).Touch(Ago(60));
        new GrokSessionDir(dir, "b", cwd: @"C:\work\two").Summary(Ago(300)).Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["a", "b"]);
    }

    [Test]
    public async Task Session_without_a_summary_is_dropped()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "nosummary").UserMessage(Ago(60), "go").Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Empty_untitled_session_is_not_listed()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "husk").Summary(Ago(60), title: null, messages: 0).Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    [Arguments("")]
    [Arguments("not json")]
    [Arguments("[1,2]")]
    [Arguments("""{"info":{"cwd":"/x"},"created_at":"2026-03-10T11:00:00Z"}""")]
    [Arguments("""{"info":{"id":7,"cwd":"/x"}}""")]
    public async Task Broken_summary_drops_only_that_session(string summary)
    {
        using var dir = TempDir.Create();
        var broken = new GrokSessionDir(dir, "broken");
        File.WriteAllText(Path.Combine(broken.FullPath, "summary.json"), summary);
        broken.Touch(Ago(60));
        new GrokSessionDir(dir, "good").Summary(Ago(300)).Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
    }

    [Test]
    public async Task Broken_signals_leave_tokens_unknown()
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "s1").Summary(Ago(300));
        File.WriteAllText(Path.Combine(session.FullPath, "signals.json"), """{"contextTokensUsed":"lots"}""");
        session.Touch(Ago(60));

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.ContextTokens).IsNull();
        await Assert.That(snapshot.ContextWindow).IsNull();
    }

    [Test]
    public async Task Garbage_lines_and_a_truncated_tail_drop_only_themselves()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .Raw("not json at all")
            .Raw("[1,2,3]")
            .Raw("""{"timestamp":"soon","method":7,"params":[]}""")
            .Raw("""{"method":"session/update","params":{"update":"nope"}}""")
            .UserMessage(Ago(100), "go")
            .Raw("""{"timestamp":1773143990,"method":"_x.ai/session/update","params":{"update":{"sessionUpdate":"turn_comp""", newline: false)
            .Touch(Ago(20));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Appended_lines_are_picked_up_on_the_next_scan()
    {
        using var dir = TempDir.Create();
        var file = new GrokSessionDir(dir, "s1").Summary(Ago(300)).UserMessage(Ago(100), "go").Touch(Ago(100));
        var source = Source(dir);

        await Assert.That(source.Scan(Ago(90)).Sessions.Single().State).IsEqualTo(SessionState.Working);

        file.Raw($$"""{"timestamp":{{Ago(60).ToUnixTimeSeconds()}},"method":"_x.ai/session/update","params":{"update":{"sessionUpdate":"turn_comp""", newline: false).Touch(Ago(60));
        await Assert.That(source.Scan(Ago(55)).Sessions.Single().State).IsEqualTo(SessionState.Working);

        file.Raw("""leted","prompt_id":"p1","stop_reason":"end_turn","agent_result":"done"}}}""").Touch(Ago(50));
        var after = source.Scan(Ago(45)).Sessions.Single();

        await Assert.That(after.State).IsEqualTo(SessionState.Idle);
        await Assert.That(after.Activity).IsEqualTo("done");
    }

    [Test]
    public async Task Untouched_session_gives_the_same_answer()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300)).UserMessage(Ago(100), "go")
            .ToolCall(Ago(90), "run_terminal_command", """{"command":"ls"}""").Touch(Ago(90));
        var source = Source(dir);

        var first = source.Scan(Ago(80)).Sessions.Single();
        var second = source.Scan(Ago(70)).Sessions.Single();

        await Assert.That(second.Activity).IsEqualTo(first.Activity);
        await Assert.That(second.State).IsEqualTo(SessionState.Working);
        await Assert.That(second.Title).IsEqualTo(first.Title);
    }

    [Test]
    public async Task Rewritten_summary_is_read_again()
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "s1").Summary(Ago(300), title: "Old title").Touch(Ago(100));
        var source = Source(dir);

        await Assert.That(source.Scan(Ago(90)).Sessions.Single().Title).IsEqualTo("Old title");

        session.Summary(Ago(300), title: "Renamed by the user").Touch(Ago(50));

        await Assert.That(source.Scan(Ago(45)).Sessions.Single().Title).IsEqualTo("Renamed by the user");
    }

    [Test]
    public async Task Tracked_session_stays_listed_when_only_its_updates_file_moves()
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "s1").Summary(Ago(TimeSpan.FromHours(8))).UserMessage(Ago(200), "go").Touch(Ago(100));
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Sessions.Count).IsEqualTo(1);

        // the dir and summary go old, only updates.jsonl keeps moving
        session.Touch(Ago(TimeSpan.FromHours(7)));
        File.SetLastWriteTimeUtc(Path.Combine(session.FullPath, "updates.jsonl"), Ago(10).UtcDateTime);

        var snapshot = source.Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.LastActivityAt).IsEqualTo(Ago(10));
    }

    [Test]
    public async Task Session_deleted_between_scans_just_disappears()
    {
        using var dir = TempDir.Create();
        var gone = new GrokSessionDir(dir, "s1").Summary(Ago(300)).Touch(Ago(30));
        new GrokSessionDir(dir, "s2").Summary(Ago(300)).Touch(Ago(30));
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Sessions).Count().IsEqualTo(2);

        Directory.Delete(gone.FullPath, recursive: true);

        await Assert.That(source.Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["s2"]);
    }

    [Test]
    public async Task Sessions_are_ordered_newest_activity_first()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "older").Summary(Ago(900)).Touch(Ago(600));
        new GrokSessionDir(dir, "newer").Summary(Ago(900)).Touch(Ago(60));

        await Assert.That(string.Join(",", Source(dir).Scan(NOW).Sessions.Select(s => s.Id))).IsEqualTo("newer,older");
    }

    [Test]
    public async Task Scanning_never_creates_files_under_the_grok_directory()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300)).UserMessage(Ago(60), "go").Touch(Ago(60));
        var before = Directory.EnumerateFileSystemEntries(dir.Path, "*", SearchOption.AllDirectories).Order().ToList();

        Source(dir).Scan(NOW);
        new GrokSessionSource(Path.Combine(dir.Path, "missing"), WINDOW).Scan(NOW);

        var after = Directory.EnumerateFileSystemEntries(dir.Path, "*", SearchOption.AllDirectories).Order().ToList();
        await Assert.That(after).IsEquivalentTo(before);
    }
}
