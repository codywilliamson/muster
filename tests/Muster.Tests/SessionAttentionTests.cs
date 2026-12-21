using Muster.Sessions;

namespace Muster.Tests;

public class SessionAttentionTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 21, 18, 0, 0, TimeSpan.Zero);

    static SessionSnapshot Session(SessionState state = SessionState.Idle, int minutes = 1, bool stale = false) =>
        new("one", AgentKind.Codex, "test", "c:/work", "work", null, null, state,
            Now.AddMinutes(-minutes), Now.AddHours(-1), Now.AddMinutes(-minutes), null,
            null, null, 0, null, null, [], [])
        { Stale = stale };

    [Test]
    public async Task Idle_turn_ages_then_can_be_marked_done_and_undone()
    {
        var attention = new SessionAttention();
        var fresh = Session();
        var old = Session(minutes: 16);
        await Assert.That(attention.Bay(fresh, Now)).IsEqualTo(SessionBay.YourMove);
        await Assert.That(attention.Bay(old, Now)).IsEqualTo(SessionBay.StandingBy);
        await Assert.That(attention.Bay(Session(stale: true), Now)).IsEqualTo(SessionBay.StandingBy);
        attention.ToggleDone(old);
        await Assert.That(attention.Bay(old, Now)).IsEqualTo(SessionBay.Done);
        attention.ToggleDone(old);
        await Assert.That(attention.Bay(old, Now)).IsEqualTo(SessionBay.StandingBy);
    }

    [Test]
    public async Task Done_is_scoped_to_one_agent_and_cleared_when_the_session_leaves()
    {
        var attention = new SessionAttention();
        var idle = Session() with { StateSince = default };
        await Assert.That(attention.Bay(idle, Now)).IsEqualTo(SessionBay.StandingBy);
        attention.ToggleDone(idle);
        var other = idle with { Agent = AgentKind.Claude };
        await Assert.That(attention.Bay(other, Now)).IsEqualTo(SessionBay.StandingBy);
        attention.Reconcile([other]);
        await Assert.That(attention.Bay(idle, Now)).IsEqualTo(SessionBay.StandingBy);
    }

    [Test]
    public async Task New_turn_clears_done_and_working_cannot_be_marked_done()
    {
        var attention = new SessionAttention();
        var idle = Session();
        attention.ToggleDone(idle);
        attention.Reconcile([Session(SessionState.Working)]);
        await Assert.That(attention.Bay(Session(SessionState.Working), Now)).IsEqualTo(SessionBay.Working);
        attention.ToggleDone(Session(SessionState.Working));
        await Assert.That(attention.Bay(idle, Now)).IsEqualTo(SessionBay.YourMove);
        attention.ToggleDone(idle);
        attention.Reconcile([Session(minutes: 2)]);
        await Assert.That(attention.Bay(idle, Now)).IsEqualTo(SessionBay.YourMove);
    }
}
