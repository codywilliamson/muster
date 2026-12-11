using Muster.Sessions;

namespace Muster.Tests;

public class SessionRosterTests
{
    static (SessionRoster Roster, FakeSource Claude, FakeSource Codex) Create()
    {
        var claude = new FakeSource(AgentKind.Claude);
        var codex = new FakeSource(AgentKind.Codex);
        return (new SessionRoster([claude, codex], new FixedClock(Sessions.T0)), claude, codex);
    }

    [Test]
    public async Task Orders_needs_you_then_working_then_idle_freshest_first()
    {
        var (roster, claude, codex) = Create();
        claude.Sessions.Add(Sessions.Make("idle-old", SessionState.Idle, stateMinutesAgo: 90));
        claude.Sessions.Add(Sessions.Make("working-old", SessionState.Working, stateMinutesAgo: 30));
        codex.Sessions.Add(Sessions.Make("idle-new", SessionState.Idle, stateMinutesAgo: 2, agent: AgentKind.Codex));
        codex.Sessions.Add(Sessions.Make("needs-you", SessionState.NeedsYou, stateMinutesAgo: 40, agent: AgentKind.Codex));
        claude.Sessions.Add(Sessions.Make("working-new", SessionState.Working, stateMinutesAgo: 1));

        roster.Poll();

        var ids = roster.Current.Sessions.Select(s => s.Id).ToArray();
        await Assert.That(ids).IsEquivalentTo(["needs-you", "working-new", "working-old", "idle-new", "idle-old"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_throwing_source_keeps_its_last_sessions_and_the_other_source_still_updates()
    {
        var (roster, claude, codex) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        codex.Sessions.Add(Sessions.Make("x1", agent: AgentKind.Codex));
        roster.Poll();

        claude.Fail = true;
        codex.Sessions.Add(Sessions.Make("x2", agent: AgentKind.Codex));
        var changed = roster.Poll();

        await Assert.That(changed).IsTrue();
        await Assert.That(roster.Current.Sessions.Select(s => s.Id)).IsEquivalentTo(["c1", "x1", "x2"]);
        await Assert.That(roster.SourceFailures).IsEqualTo(1);
    }

    [Test]
    public async Task A_source_that_keeps_failing_drops_its_sessions_after_the_limit()
    {
        var (roster, claude, codex) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        codex.Sessions.Add(Sessions.Make("x1", agent: AgentKind.Codex));
        roster.Poll();

        claude.Fail = true;
        for (var i = 1; i < SessionRoster.FAILED_POLLS_BEFORE_DROP; i++)
        {
            roster.Poll();
        }
        var beforeLimit = roster.Current.Sessions.Select(s => s.Id).ToArray();
        roster.Poll();

        await Assert.That(beforeLimit).IsEquivalentTo(["c1", "x1"]);
        await Assert.That(roster.Current.Sessions.Select(s => s.Id)).IsEquivalentTo(["x1"]);
    }

    [Test]
    public async Task A_good_scan_resets_the_failure_count()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        roster.Poll();

        claude.Fail = true;
        for (var i = 1; i < SessionRoster.FAILED_POLLS_BEFORE_DROP; i++)
        {
            roster.Poll();
        }
        claude.Fail = false;
        roster.Poll();
        claude.Fail = true;
        for (var i = 1; i < SessionRoster.FAILED_POLLS_BEFORE_DROP; i++)
        {
            roster.Poll();
        }

        await Assert.That(roster.Current.Sessions.Select(s => s.Id)).IsEquivalentTo(["c1"]);
    }

    [Test]
    public async Task A_source_that_fails_from_the_start_contributes_nothing()
    {
        var (roster, claude, codex) = Create();
        claude.Fail = true;
        codex.Sessions.Add(Sessions.Make("x1", agent: AgentKind.Codex));

        roster.Poll();

        await Assert.That(roster.Current.Sessions.Select(s => s.Id)).IsEquivalentTo(["x1"]);
    }

    [Test]
    public async Task Identical_scans_do_not_signal_a_change_even_with_fresh_pulse_lists()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        await Assert.That(roster.Poll()).IsTrue();
        var next = roster.NextChange;

        // a new snapshot instance with an equal but distinct pulse list
        claude.Sessions[0] = Sessions.Make("c1");
        var changed = roster.Poll();

        await Assert.That(changed).IsFalse();
        await Assert.That(next.IsCompleted).IsFalse();
    }

    [Test]
    public async Task A_state_change_completes_the_pending_signal()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        roster.Poll();
        var next = roster.NextChange;

        claude.Sessions[0] = claude.Sessions[0] with { State = SessionState.NeedsYou };
        roster.Poll();

        await Assert.That(next.IsCompleted).IsTrue();
        await Assert.That(roster.Current.Sessions[0].State).IsEqualTo(SessionState.NeedsYou);
        await Assert.That(roster.NextChange.IsCompleted).IsFalse();
    }

    [Test]
    public async Task A_pulse_only_change_counts_as_a_change()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        roster.Poll();

        var pulse = claude.Sessions[0].Pulse.ToArray();
        pulse[^1] = 3;
        claude.Sessions[0] = claude.Sessions[0] with { Pulse = pulse };

        await Assert.That(roster.Poll()).IsTrue();
    }

    [Test]
    public async Task A_child_change_counts_as_a_change()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1") with { Children = [Child("k1", SessionState.Working)] });
        roster.Poll();

        claude.Sessions[0] = claude.Sessions[0] with { Children = [Child("k1", SessionState.Idle)] };

        await Assert.That(roster.Poll()).IsTrue();
    }

    [Test]
    public async Task Equal_children_in_a_fresh_list_are_not_a_change()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1") with { Children = [Child("k1", SessionState.Working)] });
        roster.Poll();

        claude.Sessions[0] = claude.Sessions[0] with { Children = [Child("k1", SessionState.Working)] };

        await Assert.That(roster.Poll()).IsFalse();
    }

    static ChildSession Child(string id, SessionState state) => new(id, $"child {id}", state, null, Sessions.T0);

    [Test]
    public async Task A_trail_change_alone_counts_as_a_change()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1") with { Trail = [Step("Read: a.cs", 2)] });
        roster.Poll();

        claude.Sessions[0] = claude.Sessions[0] with { Trail = [Step("Read: a.cs", 2), Step("Bash: dotnet test", 1)] };
        var grew = roster.Poll();
        claude.Sessions[0] = claude.Sessions[0] with { Trail = [Step("Read: a.cs", 2), Step("Bash: dotnet test", 0)] };
        var moved = roster.Poll();

        await Assert.That(grew).IsTrue();
        await Assert.That(moved).IsTrue();
        await Assert.That(roster.Current.Sessions[0].Trail.Count).IsEqualTo(2);
    }

    [Test]
    public async Task An_equal_trail_in_a_fresh_list_is_not_a_change()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1") with { Trail = [Step("Read: a.cs", 2), Step("Bash: dotnet test", 1)] });
        roster.Poll();

        claude.Sessions[0] = claude.Sessions[0] with { Trail = [Step("Read: a.cs", 2), Step("Bash: dotnet test", 1)] };

        await Assert.That(roster.Poll()).IsFalse();
    }

    [Test]
    public async Task A_stale_flip_alone_counts_as_a_change()
    {
        var claude = new FakeSource(AgentKind.Claude);
        claude.Sessions.Add(Sessions.Make("c1", SessionState.Idle));
        var roster = new SessionRoster([claude], new FixedClock(Sessions.T0));
        roster.Poll();

        claude.Sessions[0] = claude.Sessions[0] with { Stale = true };

        await Assert.That(roster.Poll()).IsTrue();
        await Assert.That(roster.Current.Sessions[0].Stale).IsTrue();
    }

    static TrailStep Step(string text, int minutesAgo) => new(Sessions.T0.AddMinutes(-minutesAgo), text);

    [Test]
    public async Task Generated_at_follows_every_poll_even_without_a_change()
    {
        var claude = new FakeSource(AgentKind.Claude);
        var clock = new FixedClock(Sessions.T0);
        var roster = new SessionRoster([claude], clock);
        roster.Poll();

        clock.Now = Sessions.T0.AddSeconds(5);
        roster.Poll();

        await Assert.That(roster.Current.GeneratedAt).IsEqualTo(Sessions.T0.AddSeconds(5));
    }

    [Test]
    public async Task Run_polls_until_cancelled()
    {
        var claude = new FakeSource(AgentKind.Claude);
        var roster = new SessionRoster([claude], TimeProvider.System);
        using var cts = new CancellationTokenSource(SessionRoster.POLL_INTERVAL * 2.5);

        await roster.RunAsync(cts.Token);

        await Assert.That(claude.Scans).IsGreaterThanOrEqualTo(2);
    }
}
