using Muster.Sessions;
using Muster.Sessions.Opencode;
using static Muster.Tests.Opencode.OpencodeTestClock;

namespace Muster.Tests.Opencode;

public class OpencodeStateTests
{
    static OpencodeSessionSource Source(TempDir dir) => new(dir.Path, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Reply_without_a_completion_time_is_working()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.User("s1", Ago(30));
        db.Assistant("s1", Ago(20), completed: null);

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.Agent).IsEqualTo(AgentKind.Opencode);
        await Assert.That(snapshot.StateSince).IsEqualTo(Ago(20));
    }

    [Test]
    public async Task Completed_reply_is_idle_since_it_completed()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(100));
        db.User("s1", Ago(200));
        db.Assistant("s1", Ago(190), completed: Ago(100));

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.StateSince).IsEqualTo(Ago(100));
    }

    [Test]
    public async Task Newest_message_from_the_user_means_the_turn_is_starting()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(3));
        db.User("s1", Ago(10));
        db.Assistant("s1", Ago(100), completed: Ago(60));
        db.User("s1", Ago(3));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Reply_that_stopped_writing_long_ago_is_idle_not_working()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        var crashed = Ago(OpencodeSnapshotBuilder.WORKING_STALE_AFTER + TimeSpan.FromMinutes(1));
        db.Session("s1", crashed);
        db.Assistant("s1", crashed, completed: null);

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.StateSince).IsEqualTo(crashed);
    }

    [Test]
    public async Task Reply_that_stopped_writing_long_ago_is_stale()
    {
        using var dir = TempDir.Create();
        var crashed = Ago(OpencodeSnapshotBuilder.WORKING_STALE_AFTER + TimeSpan.FromMinutes(1));
        var db = OpencodeDb.Create(dir);
        db.Session("s1", crashed);
        db.Assistant("s1", crashed, completed: null);

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsTrue();
    }

    [Test]
    public async Task Completed_reply_quiet_for_a_long_time_is_not_stale()
    {
        using var dir = TempDir.Create();
        var quiet = Ago(OpencodeSnapshotBuilder.WORKING_STALE_AFTER + TimeSpan.FromMinutes(1));
        var db = OpencodeDb.Create(dir);
        db.Session("s1", quiet);
        db.User("s1", quiet.AddMinutes(-2));
        db.Assistant("s1", quiet.AddMinutes(-1), completed: quiet);

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsFalse();
    }

    [Test]
    public async Task A_running_question_tool_needs_you_even_after_the_working_cutoff()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        var asked = Ago(TimeSpan.FromMinutes(30));
        db.Session("s1", asked);
        var reply = db.Assistant("s1", asked, completed: null);
        db.ToolPart("s1", reply, asked, "question", "running", "{}");

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.NeedsYou);
    }

    [Test]
    public async Task A_running_bash_tool_is_working_never_needs_you()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(2));
        var reply = db.Assistant("s1", Ago(2), completed: null);
        db.ToolPart("s1", reply, Ago(2), "bash", "running", """{"command":"pnpm test"}""");

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Sessions_outside_the_window_are_not_listed()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("fresh", Ago(60));
        db.Session("old", Ago(TimeSpan.FromHours(7)));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["fresh"]);
    }

    [Test]
    public async Task Child_sessions_are_folded_into_the_parent_subagent_count()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("parent", Ago(5));
        db.Assistant("parent", Ago(5), completed: Ago(5));
        db.Session("busy-child", Ago(4), parent: "parent");
        db.Assistant("busy-child", Ago(4), completed: null);
        db.Session("done-child", Ago(4), parent: "parent");
        db.Assistant("done-child", Ago(4), completed: Ago(4));

        var snapshots = Source(dir).Scan(NOW).Sessions;

        await Assert.That(snapshots.Select(s => s.Id)).IsEquivalentTo(["parent"]);
        await Assert.That(snapshots[0].Subagents).IsEqualTo(1);
        await Assert.That(snapshots[0].State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Child_sessions_are_listed_under_the_parent_with_their_own_title()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("parent", Ago(5));
        db.Assistant("parent", Ago(5), completed: null);
        db.Session("busy-child", Ago(4), parent: "parent", title: "scan the repo (@explore subagent)");
        var reply = db.Assistant("busy-child", Ago(4), completed: null);
        db.ToolPart("busy-child", reply, Ago(4), "grep", "running", """{"pattern":"todo"}""");
        db.Session("done-child", Ago(30), parent: "parent", title: "write the notes");
        db.Assistant("done-child", Ago(30), completed: Ago(30));
        db.Session("grandchild", Ago(3), parent: "busy-child", title: "nested look");
        db.Assistant("grandchild", Ago(3), completed: Ago(3));

        var parent = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(parent.Children.Select(c => c.Id)).IsEquivalentTo(
            ["busy-child", "grandchild", "done-child"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var busy = parent.Children[0];
        await Assert.That(busy.Title).IsEqualTo("scan the repo (@explore subagent)");
        await Assert.That(busy.State).IsEqualTo(SessionState.Working);
        await Assert.That(busy.Activity).IsNotNull();
        await Assert.That(busy.StartedAt).IsEqualTo(Ago(4).AddMinutes(-1));
        await Assert.That(parent.Children[2].State).IsEqualTo(SessionState.Idle);
        await Assert.That(parent.Children[2].Activity).IsNull();
        await Assert.That(parent.Subagents).IsEqualTo(1);
    }

    [Test]
    public async Task Session_fields_come_from_the_session_row_and_workspace()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Workspace("w1", "feat/thing");
        db.Session("s1", Ago(5), title: "Fix the sender", directory: @"C:\work\demo-app\", workspace: "w1");
        db.Session("s2", Ago(9), title: "", directory: "/work/other");

        var snapshots = Source(dir).Scan(NOW).Sessions;
        var first = snapshots[0];

        await Assert.That(first.Title).IsEqualTo("Fix the sender");
        await Assert.That(first.Cwd).IsEqualTo(@"C:\work\demo-app\");
        await Assert.That(first.Project).IsEqualTo("demo-app");
        await Assert.That(first.Branch).IsEqualTo("feat/thing");
        await Assert.That(first.Pid).IsNull();
        await Assert.That(first.Entrypoint).IsNull();
        await Assert.That(first.ContextWindow).IsNull();
        await Assert.That(snapshots[1].Title).IsEqualTo("other");
        await Assert.That(snapshots[1].Branch).IsNull();
    }

    [Test]
    public async Task Title_carries_no_terminal_control_characters()
    {
        using var dir = TempDir.Create();
        OpencodeDb.Create(dir).Session("s1", Ago(5), title: "\u001b[31mred\u001b[0m \u202Etitle\nline");

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Title).IsEqualTo("[31mred[0m title line");
    }

    [Test]
    public async Task Model_and_context_tokens_come_from_the_latest_assistant_reply()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.User("s1", Ago(300));
        db.Assistant("s1", Ago(290), completed: Ago(280), model: "old-model", input: 1, cacheRead: 1, cacheWrite: 1);
        db.User("s1", Ago(100));
        db.Assistant("s1", Ago(90), completed: null, model: "new-model", input: 1000, cacheRead: 200, cacheWrite: 30);

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.Model).IsEqualTo("new-model");
        await Assert.That(snapshot.ContextTokens).IsEqualTo(1230L);
    }

    [Test]
    public async Task Reply_without_usage_yet_falls_back_to_the_previous_reply_tokens()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.Assistant("s1", Ago(90), completed: Ago(80), input: 500, cacheRead: 100);
        db.Assistant("s1", Ago(5), completed: null);

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().ContextTokens).IsEqualTo(600L);
    }
}
