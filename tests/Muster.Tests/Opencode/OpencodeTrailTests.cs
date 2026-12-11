using Muster.Sessions;
using Muster.Sessions.Opencode;
using TUnit.Assertions.Enums;
using static Muster.Tests.Opencode.OpencodeTestClock;

namespace Muster.Tests.Opencode;

public class OpencodeTrailTests
{
    const int CALLS = 11;
    const int CALLS_PER_REPLY = 3;

    static DateTimeOffset At(int call) => Ago(600 - call * 10);

    static TrailStep Step(int call) => new(At(call), $"bash: step {call}");

    static IEnumerable<TrailStep> Steps(int first, int last) => Enumerable.Range(first, last - first + 1).Select(Step);

    // replies of a few steps each, the way opencode splits a turn: some text, then the tool calls
    static void WriteCalls(OpencodeDb db, int first, int last, bool completeLast)
    {
        var reply = "";
        for (var call = first; call <= last; call++)
        {
            if ((call - first) % CALLS_PER_REPLY == 0)
            {
                var lastReply = call + CALLS_PER_REPLY > last;
                reply = db.Assistant("s1", At(call), completed: lastReply && !completeLast ? null : At(call).AddSeconds(5));
                db.TextPart("s1", reply, At(call), $"now step {call}");
            }

            db.ToolPart("s1", reply, At(call), "bash", "completed", $$"""{"command":"step {{call}}"}""");
        }
    }

    static OpencodeSessionSource Source(TempDir dir) => new(dir.Path, WINDOW, Owner.RUNNING);

    [Test]
    public async Task The_trail_is_the_last_eight_tool_parts_oldest_first_with_their_times()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.User("s1", Ago(700));
        WriteCalls(db, 1, CALLS, completeLast: false);

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.Trail).IsEquivalentTo(Steps(CALLS - ActivityTrail.MAX_STEPS + 1, CALLS), CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_idle_session_keeps_its_trail_also_when_a_scan_reuses_the_cache()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        WriteCalls(db, 1, 3, completeLast: true);
        var source = Source(dir);

        var first = source.Scan(NOW).Sessions.Single();
        var second = source.Scan(NOW.AddSeconds(1)).Sessions.Single();

        await Assert.That(first.State).IsEqualTo(SessionState.Idle);
        await Assert.That(first.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
        await Assert.That(second.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_new_prompt_hides_the_activity_and_keeps_the_trail()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        WriteCalls(db, 1, 3, completeLast: true);
        db.User("s1", Ago(5));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Activity).IsNull();
        await Assert.That(session.Trail).IsEquivalentTo(Steps(1, 3), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_cold_start_looks_no_further_back_than_the_newest_messages()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        WriteCalls(db, 1, 3, completeLast: true);
        for (var i = 0; i < OpencodeTurnReader.MESSAGE_LOOKBACK; i++)
        {
            db.User("s1", Ago(100 - i));
        }

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Trail).IsEmpty();
    }

    [Test]
    public async Task Parts_that_are_not_readable_tool_calls_are_left_out()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        var reply = db.Assistant("s1", At(1), completed: null);
        db.ToolPart("s1", reply, At(1), "bash", "completed", """{"command":"step 1"}""");
        db.Part("s1", reply, At(2), "{not json");
        db.Part("s1", reply, At(2), """{"type":"step-finish"}""");

        await Assert.That(Source(dir).Scan(NOW).Sessions.Single().Trail).IsEquivalentTo([Step(1)], CollectionOrdering.Matching);
    }
}
