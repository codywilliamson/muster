using Muster.Sessions;
using Muster.Sessions.Grok;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokStateTests
{
    static GrokSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    [Test]
    public async Task Open_turn_with_fresh_writes_is_working()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(60), "fix the build")
            .ToolCall(Ago(30), "run_terminal_command", """{"command":"dotnet test"}""")
            .Touch(Ago(30));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.StateSince).IsEqualTo(Ago(60));
        await Assert.That(session.Agent).IsEqualTo(AgentKind.Grok);
        await Assert.That(session.Activity).IsEqualTo("run_terminal_command: dotnet test");
        await Assert.That(session.Pid).IsNull();
    }

    [Test]
    public async Task Completed_turn_is_idle_and_keeps_the_agent_result_as_activity()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(120), "fix the build")
            .AgentMessage(Ago(90), "working on it")
            .TurnCompleted(Ago(60), "All done, tests pass.")
            .Touch(Ago(60));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(Ago(60));
        await Assert.That(session.Activity).IsEqualTo("All done, tests pass.");
    }

    [Test]
    public async Task Completed_turn_without_a_result_has_no_activity()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(120), "go")
            .ToolCall(Ago(100), "read_file", """{"target_file":"src/app.cs"}""")
            .TurnCompleted(Ago(60))
            .Touch(Ago(60));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.Activity).IsNull();
    }

    [Test]
    public async Task Bookkeeping_after_the_turn_ends_does_not_reopen_it()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(120), "go")
            .TurnCompleted(Ago(60), "done")
            .SummaryGenerated(Ago(50))
            .Touch(Ago(50));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Agent_output_opens_a_turn_even_when_the_prompt_was_not_seen()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .Thought(Ago(40))
            .AgentMessage(Ago(20), "reading the tests")
            .Touch(Ago(20));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.StateSince).IsEqualTo(Ago(40));
        await Assert.That(session.Activity).IsEqualTo("reading the tests");
    }

    [Test]
    public async Task Open_turn_with_old_writes_is_idle_since_the_last_write()
    {
        using var dir = TempDir.Create();
        var lastWrite = Ago(TimeSpan.FromMinutes(11));
        new GrokSessionDir(dir, "s1").Summary(Ago(3600))
            .UserMessage(Ago(TimeSpan.FromMinutes(12)), "go")
            .Touch(lastWrite);

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(lastWrite);
        await Assert.That(session.Activity).IsNull();
    }

    [Test]
    public async Task Open_turn_quiet_past_the_cutoff_is_stale()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(3600))
            .UserMessage(Ago(TimeSpan.FromMinutes(12)), "go")
            .Touch(Ago(TimeSpan.FromMinutes(11)));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsTrue();
    }

    [Test]
    public async Task Idle_session_with_no_turn_is_not_stale()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(3600)).Touch(Ago(TimeSpan.FromMinutes(11)));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Stale).IsFalse();
    }

    [Test]
    public async Task Session_with_no_turn_yet_is_idle_since_it_started()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300)).Touch(Ago(200));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(Ago(300));
    }

    [Test]
    public async Task Never_reports_needs_you_because_grok_does_not_persist_pending_prompts()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .UserMessage(Ago(200), "delete the temp folder")
            .ToolCall(Ago(190), "run_terminal_command", """{"command":"rm -rf tmp"}""")
            .Touch(Ago(190));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Summary_fields_map_onto_the_snapshot()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1", cwd: "/work/demo-app").Summary(Ago(300), model: "grok-test-1", branch: "feat/x")
            .Signals(contextTokens: 42_000, contextWindow: 256_000)
            .Touch(Ago(30));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Id).IsEqualTo("s1");
        await Assert.That(session.Cwd).IsEqualTo("/work/demo-app");
        await Assert.That(session.Project).IsEqualTo("demo-app");
        await Assert.That(session.Branch).IsEqualTo("feat/x");
        await Assert.That(session.Model).IsEqualTo("grok-test-1");
        await Assert.That(session.StartedAt).IsEqualTo(Ago(300));
        await Assert.That(session.LastActivityAt).IsEqualTo(Ago(30));
        await Assert.That(session.ContextTokens).IsEqualTo(42_000);
        await Assert.That(session.ContextWindow).IsEqualTo(256_000);
        await Assert.That(session.Entrypoint).IsNull();
    }

    [Test]
    public async Task Windows_cwd_gives_its_leaf_as_project()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1", cwd: @"C:\work\win-app\").Summary(Ago(300)).Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Project).IsEqualTo("win-app");
    }

    [Test]
    public async Task Running_context_size_on_a_chunk_updates_context_tokens()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300))
            .Signals(contextTokens: 10_000, contextWindow: 256_000)
            .UserMessage(Ago(60), "go")
            .AgentMessage(Ago(30), "hi", totalTokens: 12_345)
            .Touch(Ago(30));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.ContextTokens).IsEqualTo(12_345);
        await Assert.That(session.ContextWindow).IsEqualTo(256_000);
    }

    [Test]
    public async Task Session_kind_is_the_entrypoint()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(300), kind: "headless").Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Entrypoint).IsEqualTo("headless");
    }
}
