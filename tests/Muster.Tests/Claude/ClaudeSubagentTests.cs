using Muster.Sessions;
using static Muster.Tests.Claude.ClaudeFixture;

namespace Muster.Tests.Claude;

// subagents come from projects/<slug>/<session>/subagents/agent-<id>.meta.json and .jsonl
public class ClaudeSubagentTests
{
    [Test]
    public async Task A_background_subagent_writing_now_is_working_with_its_latest_tool_call()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        fx.Append(UserPrompt("go"));
        fx.Subagent("a1", "scan the repo", "toolu-1", Now.AddSeconds(-5), lines:
        [
            UserPrompt("look around", at: Now.AddMinutes(-3)),
            ToolUse("Grep", """{"pattern":"todo"}""", id: "t1"),
            ToolUse("Bash", """{"command":"dotnet test"}""", id: "t2"),
        ]);

        var session = fx.ScanOne();

        var child = session.Children.Single();
        await Assert.That(child.Id).IsEqualTo("a1");
        await Assert.That(child.Title).IsEqualTo("scan the repo");
        await Assert.That(child.State).IsEqualTo(SessionState.Working);
        await Assert.That(child.Activity).IsEqualTo("Bash: dotnet test");
        await Assert.That(child.StartedAt).IsEqualTo(Now.AddMinutes(-3));
        // background work keeps counting after the parent's turn ended
        await Assert.That(session.Subagents).IsEqualTo(1);
    }

    [Test]
    public async Task A_finished_subagent_is_idle_without_activity()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(UserPrompt("go"));
        fx.Subagent("a1", "write notes", "toolu-1", Now.AddSeconds(-5), finished: true, lines: [ToolUse("Bash", """{"command":"ls"}""")]);

        var child = fx.ScanOne().Children.Single();

        await Assert.That(child.State).IsEqualTo(SessionState.Idle);
        await Assert.That(child.Activity).IsNull();
    }

    [Test]
    public async Task A_quiet_background_subagent_goes_idle_after_the_stale_cutoff()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(UserPrompt("go"));
        fx.Subagent("a1", "crashed", "toolu-1", Now.AddMinutes(-30));

        await Assert.That(fx.ScanOne().Children.Single().State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task A_foreground_subagent_works_while_its_call_is_open_and_stops_at_the_result()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ToolUse("Agent", """{"description":"review the diff"}""", id: "toolu-1"));
        fx.Subagent("a1", "review the diff", "toolu-1", Now.AddMinutes(-20), shape: "foreground");
        var source = fx.Source();

        var open = source.Scan(Now).Sessions.Single();
        fx.Append(ToolResult("toolu-1"));
        var closed = source.Scan(Now).Sessions.Single();

        await Assert.That(open.Children.Single().State).IsEqualTo(SessionState.Working);
        await Assert.That(open.Subagents).IsEqualTo(1);
        await Assert.That(closed.Children.Single().State).IsEqualTo(SessionState.Idle);
        await Assert.That(closed.Subagents).IsEqualTo(0);
    }

    [Test]
    public async Task An_open_call_with_no_files_yet_is_a_working_child_named_by_its_description()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ToolUse("Agent", """{"description":"explore","prompt":"look"}""", id: "toolu-9"));

        var child = fx.ScanOne().Children.Single();

        await Assert.That(child.Id).IsEqualTo("toolu-9");
        await Assert.That(child.Title).IsEqualTo("explore");
        await Assert.That(child.State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Hundreds_of_finished_subagents_are_cut_to_the_cap()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(UserPrompt("go"));
        for (var i = 0; i < 60; i++)
        {
            fx.Subagent($"done{i:00}", $"task {i}", $"toolu-{i}", Now.AddMinutes(-i - 1), finished: true);
        }

        fx.Subagent("live", "still going", "toolu-live", Now.AddSeconds(-2));

        var session = fx.ScanOne();

        await Assert.That(session.Children).Count().IsEqualTo(ChildList.MAX_CHILDREN);
        await Assert.That(session.Children[0].Id).IsEqualTo("live");
        await Assert.That(session.Children[1].Id).IsEqualTo("done00");
        await Assert.That(session.Subagents).IsEqualTo(1);
    }

    [Test]
    public async Task A_finished_meta_rewrite_is_picked_up_on_the_next_scan()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(UserPrompt("go"));
        fx.Subagent("a1", "job", "toolu-1", Now.AddSeconds(-5));
        var source = fx.Source();
        var before = source.Scan(Now).Sessions.Single().Children.Single().State;

        fx.Subagent("a1", "job", "toolu-1", Now.AddSeconds(-1), finished: true);
        var after = source.Scan(Now).Sessions.Single().Children.Single().State;

        await Assert.That(before).IsEqualTo(SessionState.Working);
        await Assert.That(after).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task A_broken_meta_file_is_skipped()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(UserPrompt("go"));
        fx.Subagent("good", "job", "toolu-1", Now.AddSeconds(-5));
        File.WriteAllText(Path.Combine(fx.SubagentsFolder, "agent-bad.meta.json"), "{not json");

        await Assert.That(fx.ScanOne().Children.Select(c => c.Id)).IsEquivalentTo(["good"]);
    }
}
