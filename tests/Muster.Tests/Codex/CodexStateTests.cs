using Muster.Sessions;
using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexStateTests
{
    static CodexSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    [Test]
    public async Task Open_turn_with_fresh_writes_is_working()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(60)).FunctionCall(Ago(30), "shell", """{"command":["bash","-lc","ls"]}""").Touch(Ago(30));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.StateSince).IsEqualTo(Ago(60));
        await Assert.That(session.Agent).IsEqualTo(AgentKind.Codex);
        await Assert.That(session.Pid).IsNull();
    }

    [Test]
    public async Task Completed_turn_is_idle_and_keeps_the_last_message_as_activity()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(120)).TaskComplete(Ago(60), "All done, tests pass.").Touch(Ago(60));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(Ago(60));
        await Assert.That(session.Activity).IsEqualTo("All done, tests pass.");
    }

    [Test]
    public async Task Open_turn_with_old_writes_is_idle_since_the_last_write()
    {
        using var dir = TempDir.Create();
        var lastWrite = Ago(TimeSpan.FromMinutes(11));
        new RolloutFile(dir, Ago(3600), "s1").TaskStarted(Ago(TimeSpan.FromMinutes(12))).Touch(lastWrite);

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(lastWrite);
    }

    [Test]
    public async Task Open_turn_quiet_past_the_cutoff_is_stale()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "s1").TaskStarted(Ago(TimeSpan.FromMinutes(12))).Touch(Ago(TimeSpan.FromMinutes(11)));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsTrue();
    }

    [Test]
    public async Task Ended_turn_quiet_for_a_long_time_is_not_stale()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "s1").TaskStarted(Ago(TimeSpan.FromMinutes(13))).TaskComplete(Ago(TimeSpan.FromMinutes(12))).Touch(Ago(TimeSpan.FromMinutes(11)));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsFalse();
    }

    [Test]
    public async Task Working_turn_is_not_stale()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(20)).Touch(Ago(20));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsFalse();
    }

    [Test]
    public async Task Aborted_turn_is_idle_with_no_activity()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(120))
            .FunctionCall(Ago(100), "shell", """{"command":["ls"]}""").TurnAborted(Ago(60)).Touch(Ago(60));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.Activity).IsNull();
    }

    [Test]
    public async Task Second_turn_after_a_complete_one_is_working_again()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(600), "s1").TaskStarted(Ago(500)).TaskComplete(Ago(400)).TaskStarted(Ago(20)).Touch(Ago(20));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Needs_you_is_never_reported()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(600), "s1").TaskStarted(Ago(500))
            .FunctionCall(Ago(400), "shell", """{"command":["rm","-rf","x"]}""").Touch(Ago(400));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsNotEqualTo(SessionState.NeedsYou);
    }

    [Test]
    public async Task Meta_fields_become_project_branch_and_entrypoint()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1", cwd: @"C:\work\demo-app\", branch: "main", originator: "codex_exec").Touch(Ago(30));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Id).IsEqualTo("s1");
        await Assert.That(session.Project).IsEqualTo("demo-app");
        await Assert.That(session.Cwd).IsEqualTo(@"C:\work\demo-app\");
        await Assert.That(session.Branch).IsEqualTo("main");
        await Assert.That(session.Entrypoint).IsEqualTo("codex_exec");
        await Assert.That(session.StartedAt).IsEqualTo(Ago(300));
    }

    [Test]
    public async Task Model_and_context_come_from_the_latest_lines()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(200), window: 258_000)
            .TurnContext(Ago(199), "model-a").TokenCount(Ago(150), 10_000)
            .TurnContext(Ago(100), "model-b").TokenCount(Ago(90), 42_000, window: 272_000)
            .TokenCountWithoutInfo(Ago(80)).Touch(Ago(80));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Model).IsEqualTo("model-b");
        await Assert.That(session.ContextTokens).IsEqualTo(42_000L);
        await Assert.That(session.ContextWindow).IsEqualTo(272_000L);
    }

    [Test]
    public async Task Context_window_falls_back_to_task_started()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(300), "s1").TaskStarted(Ago(200), window: 258_000).Touch(Ago(200));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.ContextWindow).IsEqualTo(258_000L);
        await Assert.That(session.ContextTokens).IsNull();
    }
}
