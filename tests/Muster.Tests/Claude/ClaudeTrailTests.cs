using Muster.Sessions;
using TUnit.Assertions.Enums;

namespace Muster.Tests.Claude;

public class ClaudeTrailTests
{
    const int CALLS = 11;
    // enough tool output to push everything before it out of the tail's first read
    const int PADDING_BYTES = 5 * 1024 * 1024;

    static DateTimeOffset At(int call) => ClaudeFixture.Now.AddSeconds(-600 + call * 10);

    static string Call(int call) =>
        ClaudeFixture.ToolUse("Bash", $$"""{"command":"step {{call}}"}""", id: $"tool-{call}", at: At(call));

    static TrailStep Step(int call) => new(At(call), $"Bash: step {call}");

    static IEnumerable<TrailStep> Steps(int first, int last) => Enumerable.Range(first, last - first + 1).Select(Step);

    // every call is announced and answered, the way a real turn reads
    static void WriteCalls(ClaudeFixture fx, int first, int last)
    {
        for (var call = first; call <= last; call++)
        {
            fx.Append(ClaudeFixture.AssistantText($"now step {call}", at: At(call).AddSeconds(-1)));
            fx.Append(Call(call));
            fx.Append(ClaudeFixture.ToolResult($"tool-{call}", at: At(call).AddSeconds(1)));
        }
    }

    [Test]
    public async Task The_trail_is_the_last_eight_tool_calls_oldest_first_with_their_times()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.UserPrompt("run the steps", at: At(0)));
        WriteCalls(fx, 1, CALLS);

        var session = fx.ScanOne();

        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
        await Assert.That(session.Activity).IsEqualTo($"Bash: step {CALLS}");
    }

    [Test]
    public async Task An_idle_session_keeps_its_trail_after_the_activity_is_gone()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "idle");
        WriteCalls(fx, 1, 3);

        var session = fx.ScanOne();

        await Assert.That(session.Activity).IsNull();
        await Assert.That(session.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_new_prompt_does_not_wipe_the_trail()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        WriteCalls(fx, 1, 2);
        fx.Append(ClaudeFixture.UserPrompt("and now something else", at: At(3)));

        await Assert.That(fx.ScanOne().Trail).IsEquivalentTo(Steps(1, 2), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_cold_start_sees_only_what_the_first_tail_read_covers()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        WriteCalls(fx, 1, 4);
        fx.Append(ClaudeFixture.AssistantText(new string('x', PADDING_BYTES), at: At(5)));
        WriteCalls(fx, 6, 8);

        await Assert.That(fx.ScanOne().Trail).IsEquivalentTo(Steps(6, 8), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Later_scans_add_to_the_trail_the_first_scan_built()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        WriteCalls(fx, 1, 6);
        var source = fx.Source();
        source.Scan(ClaudeFixture.Now);

        WriteCalls(fx, 7, CALLS);
        var session = source.Scan(ClaudeFixture.Now).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Every_tool_call_of_one_line_is_a_step_and_subagent_lines_are_none()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        var two = """{"type":"tool_use","id":"t1","name":"Read","input":{"file_path":"/work/demo-app/a.cs"}},{"type":"tool_use","id":"t2","name":"Grep","input":{"pattern":"todo"}}""";
        fx.Append(ClaudeFixture.Assistant(two, at: At(1)));
        fx.Append(ClaudeFixture.Assistant("""{"type":"tool_use","id":"t3","name":"Bash","input":{"command":"inside a subagent"}}""", at: At(2), sidechain: true));

        await Assert.That(fx.ScanOne().Trail).IsEquivalentTo(
            [new TrailStep(At(1), "Read: a.cs"), new TrailStep(At(1), "Grep: todo")], CollectionOrdering.Matching);
    }
}
