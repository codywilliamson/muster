using Muster.Sessions;
using Muster.Sessions.Cursor;
using TUnit.Assertions.Enums;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

public class CursorTrailTests
{
    const int CALLS = 11;

    static DateTimeOffset At(int call) => Ago(600 - call * 10);

    static TrailStep Step(int call) => new(At(call), $"run_terminal_cmd: step {call}");

    static IEnumerable<TrailStep> Steps(int first, int last) => Enumerable.Range(first, last - first + 1).Select(Step);

    static FakeBubble Call(int call, bool timed = true) =>
        FakeBubble.ToolCall("run_terminal_cmd", $$"""{"command":"step {{call}}"}""") with { CreatedAt = timed ? At(call) : null };

    static List<FakeBubble> Calls(int first, int last, bool timed = true) =>
        [.. Enumerable.Range(first, last - first + 1).Select(call => Call(call, timed))];

    static SessionSnapshot ScanOne(FakeComposer composer)
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(composer);
        return new CursorSessionSource(data.Root, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single();
    }

    [Test]
    public async Task The_trail_is_the_last_eight_bubbles_oldest_first_with_their_times()
    {
        var session = ScanOne(new FakeComposer("c1", Ago(5)) { Status = "generating", Bubbles = Calls(1, CALLS) });

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
        await Assert.That(session.Activity).IsEqualTo($"run_terminal_cmd: step {CALLS}");
    }

    [Test]
    public async Task An_idle_session_keeps_its_trail()
    {
        var session = ScanOne(new FakeComposer("c1", Ago(5)) { Status = "completed", Bubbles = Calls(1, 3) });

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Bubbles_without_a_time_stay_in_the_trail_at_the_last_write()
    {
        var session = ScanOne(new FakeComposer("c1", Ago(5)) { Status = "generating", Bubbles = Calls(1, 4, timed: false) });

        await Assert.That(session.Trail).IsEquivalentTo(
            Enumerable.Range(1, 4).Select(call => new TrailStep(Ago(5), $"run_terminal_cmd: step {call}")), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_bubble_that_is_missing_or_says_nothing_is_skipped()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        List<FakeBubble> bubbles = [Call(1), new FakeBubble(2, "") { CreatedAt = At(2) }, Call(3), Call(4)];
        data.Add(new FakeComposer("c1", Ago(5)) { Status = "generating", Bubbles = bubbles });
        data.Run("DELETE FROM cursorDiskKV WHERE key = $a", "bubbleId:c1:c1-b2");

        var session = new CursorSessionSource(data.Root, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single();

        await Assert.That(session.Trail).IsEquivalentTo([Step(1), Step(4)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_bubble_with_only_a_client_start_time_is_placed_by_it()
    {
        var started = At(1).ToUnixTimeMilliseconds();
        string?[] bubbles =
        [
            """{"text":"reading the parser","timingInfo":{"clientStartTime":""" + started + ".25}}",
            """{"text":"no time on this one"}""",
            """{"text":"done"}""",
        ];

        var read = CursorTrail.From(bubbles, Ago(5).ToUnixTimeMilliseconds());

        await Assert.That(read.Steps).IsEquivalentTo(
            [
                new TrailStep(DateTimeOffset.FromUnixTimeMilliseconds(started), "reading the parser"),
                new TrailStep(Ago(5), "no time on this one"),
                new TrailStep(Ago(5), "done"),
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_numeric_created_at_is_read_as_unix_ms_and_a_time_after_the_next_step_is_ignored()
    {
        var created = At(2).ToUnixTimeMilliseconds();
        var late = Ago(1).ToUnixTimeMilliseconds();
        string?[] bubbles =
        [
            """{"text":"first","createdAt":""" + created + "}",
            """{"text":"clock ran ahead","createdAt":""" + late + "}",
            """{"text":"done"}""",
        ];

        var read = CursorTrail.From(bubbles, Ago(5).ToUnixTimeMilliseconds());

        await Assert.That(read.Steps).IsEquivalentTo(
            [
                new TrailStep(DateTimeOffset.FromUnixTimeMilliseconds(created), "first"),
                new TrailStep(Ago(5), "clock ran ahead"),
                new TrailStep(Ago(5), "done"),
            ],
            CollectionOrdering.Matching);
    }
}
