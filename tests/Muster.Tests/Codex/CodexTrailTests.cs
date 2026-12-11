using Muster.Sessions;
using Muster.Sessions.Codex;
using TUnit.Assertions.Enums;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexTrailTests
{
    const int CALLS = 11;
    // enough output to push everything before it out of the tail's first read
    const int PADDING_BYTES = 5 * 1024 * 1024;

    static DateTimeOffset At(int call) => Ago(600 - call * 10);

    static TrailStep Step(int call) => new(At(call), $"exec_command: step {call}");

    static IEnumerable<TrailStep> Steps(int first, int last) => Enumerable.Range(first, last - first + 1).Select(Step);

    static RolloutFile WriteCalls(RolloutFile file, int first, int last)
    {
        for (var call = first; call <= last; call++)
        {
            file.Reasoning(At(call).AddSeconds(-1)).FunctionCall(At(call), "exec_command", $$"""{"cmd":"step {{call}}"}""");
        }

        return file;
    }

    static RolloutFile Started(TempDir dir) => new RolloutFile(dir, Ago(900), "s1").TaskStarted(Ago(800));

    [Test]
    public async Task The_trail_is_the_last_eight_activities_oldest_first_with_their_times()
    {
        using var dir = TempDir.Create();
        WriteCalls(Started(dir), 1, CALLS).Touch(Ago(10));

        var session = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_message_codex_writes_three_times_is_one_step()
    {
        using var dir = TempDir.Create();
        WriteCalls(Started(dir), 1, 2)
            .Event(At(3), """{"type":"agent_message","message":"all green"}""")
            .AssistantMessage(At(3).AddSeconds(1), "all green")
            .TaskComplete(At(3).AddSeconds(2), "all green")
            .Touch(Ago(10));

        var session = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(
            [Step(1), Step(2), new TrailStep(At(3).AddSeconds(2), "all green")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_idle_session_keeps_its_trail_after_the_activity_is_gone()
    {
        using var dir = TempDir.Create();
        WriteCalls(Started(dir), 1, 3).TurnAborted(At(4)).Touch(Ago(10));

        var session = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.Activity).IsNull();
        await Assert.That(session.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_cold_start_sees_only_what_the_first_tail_read_covers()
    {
        using var dir = TempDir.Create();
        var file = WriteCalls(Started(dir), 1, 4);
        file.Response(At(5), $$"""{"type":"function_call_output","output":"{{new string('x', PADDING_BYTES)}}"}""");
        WriteCalls(file, 6, 8).Touch(Ago(10));

        var session = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(Steps(6, 8), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Later_scans_add_to_the_trail_the_first_scan_built()
    {
        using var dir = TempDir.Create();
        var file = WriteCalls(Started(dir), 1, 6).Touch(Ago(20));
        var source = new CodexSessionSource(dir.Path, WINDOW);
        source.Scan(NOW);

        WriteCalls(file, 7, CALLS).Touch(Ago(10));
        var session = source.Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_rollout_replaced_by_a_shorter_one_starts_the_trail_over()
    {
        using var dir = TempDir.Create();
        var file = WriteCalls(Started(dir), 1, 5).Touch(Ago(20));
        var source = new CodexSessionSource(dir.Path, WINDOW);
        await Assert.That(source.Scan(NOW).Sessions.Single().Trail.Count).IsEqualTo(5);

        // keep the head and the first two calls, as a rewrite of the file would
        var kept = File.ReadAllLines(file.FullPath).TakeWhile(line => !line.Contains("step 3")).ToArray();
        File.WriteAllLines(file.FullPath, kept[..^1]);
        file.Touch(Ago(10));

        await Assert.That(source.Scan(NOW).Sessions.Single().Trail).IsEquivalentTo(Steps(1, 2), CollectionOrdering.Matching);
    }
}
