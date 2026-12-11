using Muster.Sessions;
using Muster.Sessions.Grok;
using TUnit.Assertions.Enums;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokTrailTests
{
    const int CALLS = 11;
    // enough output to push everything before it out of the tail's first read
    const int PADDING_BYTES = 5 * 1024 * 1024;

    static DateTimeOffset At(int call) => Ago(600 - call * 10);

    static TrailStep Step(int call) => new(At(call), $"run_terminal_command: step {call}");

    static IEnumerable<TrailStep> Steps(int first, int last) => Enumerable.Range(first, last - first + 1).Select(Step);

    static GrokSessionDir WriteCalls(GrokSessionDir session, int first, int last)
    {
        for (var call = first; call <= last; call++)
        {
            session.Thought(At(call).AddSeconds(-1)).ToolCall(At(call), "run_terminal_command", $$"""{"command":"step {{call}}"}""");
        }

        return session;
    }

    static GrokSessionDir Started(TempDir dir) => new GrokSessionDir(dir, "s1").Summary(Ago(900)).UserMessage(Ago(800), "run the steps");

    [Test]
    public async Task The_trail_is_the_last_eight_tool_calls_oldest_first_with_their_times()
    {
        using var dir = TempDir.Create();
        WriteCalls(Started(dir), 1, CALLS).Touch(Ago(10));

        var session = new GrokSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Streamed_chunks_stay_out_and_the_turn_result_goes_in()
    {
        using var dir = TempDir.Create();
        WriteCalls(Started(dir), 1, 2)
            .AgentMessage(At(3), "all ")
            .AgentMessage(At(3), "green")
            .TurnCompleted(At(4), "all green")
            .Touch(Ago(10));

        var session = new GrokSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo(
            [Step(1), Step(2), new TrailStep(At(4), "all green")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_idle_session_keeps_its_trail_after_the_activity_is_gone()
    {
        using var dir = TempDir.Create();
        WriteCalls(Started(dir), 1, 3).TurnCompleted(At(4)).Touch(Ago(10));

        var session = new GrokSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.Activity).IsNull();
        await Assert.That(session.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_cold_start_sees_only_what_the_first_tail_read_covers()
    {
        using var dir = TempDir.Create();
        var session = WriteCalls(Started(dir), 1, 4);
        session.AgentMessage(At(5), new string('x', PADDING_BYTES));
        WriteCalls(session, 6, 8).Touch(Ago(10));

        var snapshot = new GrokSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.Trail).IsEquivalentTo(Steps(6, 8), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Later_scans_add_to_the_trail_the_first_scan_built()
    {
        using var dir = TempDir.Create();
        var session = WriteCalls(Started(dir), 1, 6).Touch(Ago(20));
        var source = new GrokSessionSource(dir.Path, WINDOW);
        source.Scan(NOW);

        WriteCalls(session, 7, CALLS).Touch(Ago(10));
        var snapshot = source.Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
    }
}
