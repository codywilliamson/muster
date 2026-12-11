using Muster.Sessions;

namespace Muster.Tests.Claude;

public class ClaudeTranscriptTests
{
    static string Line(params string[] lines) => string.Join("\n", lines) + "\n";

    [Test]
    public async Task Registry_name_wins_the_title()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle", name: "From registry");
        fx.Append(ClaudeFixture.CustomTitle("From custom title"));

        await Assert.That(fx.ScanOne().Title).IsEqualTo("From registry");
    }

    [Test]
    public async Task Custom_title_is_next_and_the_newest_one_wins()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        fx.AppendRaw(Line(ClaudeFixture.CustomTitle("Old title"), ClaudeFixture.UserPrompt("some prompt"), ClaudeFixture.CustomTitle("New title")));

        await Assert.That(fx.ScanOne().Title).IsEqualTo("New title");
    }

    [Test]
    public async Task Last_prompt_words_are_the_last_fallback()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        fx.AppendRaw(Line(
            ClaudeFixture.UserPrompt("first ask"),
            ClaudeFixture.UserPrompt("please   refactor the\nparser module so that it never allocates anything at all anymore")));

        var title = fx.ScanOne().Title;

        await Assert.That(title).StartsWith("please refactor the parser module");
        await Assert.That(title.Length).IsLessThanOrEqualTo(60);
    }

    [Test]
    public async Task Injected_text_is_not_a_prompt_title()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        fx.AppendRaw(Line(ClaudeFixture.UserPrompt("real ask"), ClaudeFixture.UserPrompt("<command-name>/clear</command-name>")));

        await Assert.That(fx.ScanOne().Title).IsEqualTo("real ask");
    }

    [Test]
    public async Task No_name_no_transcript_gives_empty_title()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");

        await Assert.That(fx.ScanOne().Title).IsEqualTo("");
    }

    [Test]
    public async Task Context_tokens_model_and_branch_come_from_the_newest_main_chain_assistant_line()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(
            ClaudeFixture.Assistant("""{"type":"text","text":"a"}""", input: 1, cacheRead: 2, cacheCreate: 3, model: "old-model", branch: "old-branch"),
            ClaudeFixture.Assistant("""{"type":"text","text":"b"}""", input: 100, cacheRead: 2000, cacheCreate: 30, model: "new-model", branch: "feat/x"),
            // sidechain and synthetic lines must not win
            ClaudeFixture.Assistant("""{"type":"text","text":"c"}""", input: 9999, model: "sub-model", sidechain: true, branch: "side"),
            ClaudeFixture.Assistant("""{"type":"text","text":"d"}""", input: 0, model: "<synthetic>", branch: "feat/x")));

        var session = fx.ScanOne();

        await Assert.That(session.ContextTokens).IsEqualTo(2130L);
        await Assert.That(session.Model).IsEqualTo("new-model");
        await Assert.That(session.Branch).IsEqualTo("feat/x");
        await Assert.That(session.ContextWindow).IsNull();
    }

    [Test]
    public async Task Bash_activity_shows_the_command()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.ToolUse("Bash", """{"command":"dotnet test\n  --no-build","description":"run tests"}"""));

        await Assert.That(fx.ScanOne().Activity).IsEqualTo("Bash: dotnet test --no-build");
    }

    [Test]
    [Arguments("""{"file_path":"/repo/src/deep/Program.cs","old_string":"x"}""", "Edit: Program.cs")]
    [Arguments("""{"file_path":"C:\\repo\\src\\Program.cs"}""", "Edit: Program.cs")]
    [Arguments("""{"pattern":"TODO","path":"/repo"}""", "Edit: TODO")]
    [Arguments("""{"unrelated":5}""", "Edit")]
    public async Task Tool_activity_picks_the_telling_field(string input, string expected)
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.ToolUse("Edit", input));

        await Assert.That(fx.ScanOne().Activity).IsEqualTo(expected);
    }

    [Test]
    public async Task Long_activity_is_clipped_to_the_limit()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.ToolUse("Bash", $$"""{"command":"echo {{new string('x', 500)}}"}"""));

        var activity = fx.ScanOne().Activity!;

        await Assert.That(activity.Length).IsEqualTo(SessionSnapshot.ACTIVITY_MAX_LENGTH);
        await Assert.That(activity).EndsWith("...");
    }

    [Test]
    public async Task Assistant_text_is_a_trimmed_single_line_snippet()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.AssistantText("  Looking at the\n\nparser now.  "));

        await Assert.That(fx.ScanOne().Activity).IsEqualTo("Looking at the parser now.");
    }

    [Test]
    public async Task Idle_hides_a_leftover_tool_call_but_keeps_text()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        fx.Append(ClaudeFixture.ToolUse("Bash", """{"command":"ls"}"""));
        await Assert.That(fx.ScanOne().Activity).IsNull();

        fx.Append(ClaudeFixture.AssistantText("All done."));
        await Assert.That(fx.ScanOne().Activity).IsEqualTo("All done.");
    }

    [Test]
    public async Task New_prompt_clears_the_old_activity()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(ClaudeFixture.ToolUse("Bash", """{"command":"ls"}"""), ClaudeFixture.ToolResult(), ClaudeFixture.UserPrompt("next thing")));

        await Assert.That(fx.ScanOne().Activity).IsNull();
    }

    [Test]
    public async Task Unanswered_agent_tool_call_counts_as_a_running_subagent()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(
            ClaudeFixture.ToolUse("Agent", """{"description":"explore","prompt":"look"}""", id: "agent-1"),
            ClaudeFixture.ToolUse("Task", """{"description":"review"}""", id: "agent-2"),
            ClaudeFixture.ToolUse("Bash", """{"command":"ls"}""", id: "bash-1")));
        await Assert.That(fx.ScanOne().Subagents).IsEqualTo(2);

        fx.Append(ClaudeFixture.ToolResult("agent-1"));
        await Assert.That(fx.ScanOne().Subagents).IsEqualTo(1);
    }

    [Test]
    public async Task Idle_session_reports_no_subagents()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        fx.Append(ClaudeFixture.ToolUse("Agent", """{"description":"explore"}""", id: "agent-1"));

        await Assert.That(fx.ScanOne().Subagents).IsEqualTo(0);
    }

    [Test]
    public async Task Pulse_buckets_events_per_minute_oldest_first()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(
            ClaudeFixture.AssistantText("a", at: ClaudeFixture.Now.AddSeconds(-5)),
            ClaudeFixture.AssistantText("b", at: ClaudeFixture.Now.AddSeconds(-50)),
            ClaudeFixture.UserPrompt("c", at: ClaudeFixture.Now.AddSeconds(-61)),
            ClaudeFixture.AssistantText("d", at: ClaudeFixture.Now.AddMinutes(-29).AddSeconds(-30)),
            // outside the 30 minute window
            ClaudeFixture.AssistantText("e", at: ClaudeFixture.Now.AddMinutes(-31)),
            ClaudeFixture.CustomTitle("not an event")));

        var pulse = fx.ScanOne().Pulse;

        await Assert.That(pulse.Count).IsEqualTo(SessionSnapshot.PULSE_MINUTES);
        await Assert.That(pulse[29]).IsEqualTo(2);
        await Assert.That(pulse[28]).IsEqualTo(1);
        await Assert.That(pulse[0]).IsEqualTo(1);
        await Assert.That(pulse.Sum()).IsEqualTo(4);
    }

    [Test]
    public async Task Pulse_slides_as_time_moves_on()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.AssistantText("a", at: ClaudeFixture.Now.AddSeconds(-5)));
        var source = fx.Source();
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().Pulse[29]).IsEqualTo(1);

        var later = source.Scan(ClaudeFixture.Now.AddMinutes(10)).Sessions.Single().Pulse;

        await Assert.That(later[29]).IsEqualTo(0);
        await Assert.That(later[19]).IsEqualTo(1);
    }

    [Test]
    public async Task Malformed_lines_are_dropped_and_the_rest_still_count()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(
            "this is not json",
            "{\"type\":\"assistant\",\"message\":{\"model\":",
            "[1,2,3]",
            "{\"type\":\"assistant\",\"message\":{\"usage\":\"wrong shape\",\"content\":42,\"model\":7}}",
            """{"type":"assistant","message":{"model":"ok-model","usage":{"input_tokens":"x"},"content":[1,"two",{"type":"text","text":5}]}}""",
            ClaudeFixture.AssistantText("fine", at: ClaudeFixture.Now.AddSeconds(-1))));

        var session = fx.ScanOne();

        await Assert.That(session.Model).IsEqualTo("model-x");
        await Assert.That(session.Activity).IsEqualTo("fine");
    }

    [Test]
    public async Task Truncated_last_line_waits_for_its_newline()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        var source = fx.Source();
        var full = ClaudeFixture.AssistantText("half written line");
        fx.AppendRaw(ClaudeFixture.AssistantText("first") + "\n" + full[..40]);
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().Activity).IsEqualTo("first");

        fx.AppendRaw(full[40..] + "\n");

        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().Activity).IsEqualTo("half written line");
    }

    [Test]
    public async Task Appended_lines_are_picked_up_without_a_full_reparse()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.AssistantText("one", at: ClaudeFixture.Now.AddSeconds(-3)));
        var source = fx.Source();
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().Pulse.Sum()).IsEqualTo(1);

        fx.Append(ClaudeFixture.AssistantText("two", at: ClaudeFixture.Now.AddSeconds(-2)));
        var again = source.Scan(ClaudeFixture.Now).Sessions.Single();
        // an unchanged file is not re-read, so nothing is counted twice
        var third = source.Scan(ClaudeFixture.Now).Sessions.Single();

        await Assert.That(again.Activity).IsEqualTo("two");
        await Assert.That(again.Pulse.Sum()).IsEqualTo(2);
        await Assert.That(third.Pulse.Sum()).IsEqualTo(2);
    }

    [Test]
    public async Task Truncated_file_starts_over()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(ClaudeFixture.AssistantText("a long first line to make the file big"), ClaudeFixture.AssistantText("second")));
        var source = fx.Source();
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().Pulse.Sum()).IsEqualTo(2);

        fx.Overwrite(ClaudeFixture.ToolUse("Bash", """{"command":"x"}""") + "\n");
        var session = source.Scan(ClaudeFixture.Now).Sessions.Single();

        await Assert.That(session.Activity).IsEqualTo("Bash: x");
        await Assert.That(session.Pulse.Sum()).IsEqualTo(1);
    }

    [Test]
    public async Task Transcript_is_found_even_when_cwd_does_not_match_the_slug()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy", cwd: "/somewhere/else");
        fx.Append(ClaudeFixture.AssistantText("found me"));

        await Assert.That(fx.ScanOne().Activity).IsEqualTo("found me");
    }

    [Test]
    [Arguments("HEAD")]
    [Arguments("")]
    public async Task Head_or_empty_branch_clears_an_earlier_branch(string branch)
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(
            ClaudeFixture.AssistantText("a"),
            ClaudeFixture.Assistant("""{"type":"text","text":"b"}""", branch: branch)));

        await Assert.That(fx.ScanOne().Branch).IsNull();
    }

    [Test]
    public async Task Line_without_a_branch_field_keeps_the_branch()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.AppendRaw(Line(ClaudeFixture.AssistantText("a"), ClaudeFixture.CustomTitle("named")));

        await Assert.That(fx.ScanOne().Branch).IsEqualTo("main");
    }

    [Test]
    public async Task Title_and_activity_carry_no_terminal_control_characters()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy", name: "\u001b]0;pwned\u0007 named \u202Eevil");
        fx.Append(ClaudeFixture.ToolUse("Bash", """{"command":"echo \u001b[2J clear"}"""));

        var session = fx.ScanOne();

        await Assert.That(session.Title).IsEqualTo("]0;pwned named evil");
        await Assert.That(DisplayTextTests.IsSafe(session.Activity!)).IsTrue();
    }

    [Test]
    public async Task Transcript_that_appears_later_is_picked_up()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        var source = fx.Source();
        await Assert.That(source.Scan(ClaudeFixture.Now).Sessions.Single().Activity).IsNull();

        fx.Append(ClaudeFixture.AssistantText("hello"));

        // the lookup retry waits a few seconds of scan time
        await Assert.That(source.Scan(ClaudeFixture.Now.AddSeconds(10)).Sessions.Single().Activity).IsEqualTo("hello");
    }
}
