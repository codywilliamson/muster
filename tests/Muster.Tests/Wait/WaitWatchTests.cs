using Muster.Features.Wait;
using Muster.Sessions;
using Muster.Shared.Json;

namespace Muster.Tests.Wait;

public class WaitWatchTests
{
    static SessionSnapshot S(string id, SessionState state, AgentKind agent = AgentKind.Claude) => Sessions.Make(id, state, agent: agent);

    [Test]
    public async Task A_session_that_already_needs_you_matches_on_the_first_look()
    {
        var watch = new WaitWatch(WaitTarget.NeedsYou, null);

        var match = watch.Observe([S("a", SessionState.Working), S("b", SessionState.NeedsYou)]);

        await Assert.That(match!.Reason).IsEqualTo(WaitReason.NeedsYou);
        await Assert.That(match.Session.Id).IsEqualTo("b");
    }

    [Test]
    public async Task A_session_that_enters_needs_you_later_matches_then()
    {
        var watch = new WaitWatch(WaitTarget.NeedsYou, null);

        var first = watch.Observe([S("a", SessionState.Working)]);
        var second = watch.Observe([S("a", SessionState.NeedsYou)]);

        await Assert.That(first).IsNull();
        await Assert.That(second!.Session.Id).IsEqualTo("a");
    }

    [Test]
    public async Task Needs_you_ignores_a_turn_that_ends()
    {
        var watch = new WaitWatch(WaitTarget.NeedsYou, null);

        watch.Observe([S("a", SessionState.Working)]);

        await Assert.That(watch.Observe([S("a", SessionState.Idle)])).IsNull();
    }

    [Test]
    public async Task Done_matches_working_to_idle_seen_after_the_start()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        var first = watch.Observe([S("a", SessionState.Working)]);
        var second = watch.Observe([S("a", SessionState.Idle)]);

        await Assert.That(first).IsNull();
        await Assert.That(second!.Reason).IsEqualTo(WaitReason.Done);
        await Assert.That(second.Session.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Done_ignores_a_session_that_was_idle_all_along()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Idle)]);

        await Assert.That(watch.Observe([S("a", SessionState.Idle)])).IsNull();
    }

    [Test]
    public async Task Done_ignores_sessions_that_need_you()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        await Assert.That(watch.Observe([S("a", SessionState.NeedsYou)])).IsNull();
    }

    [Test]
    public async Task Done_still_matches_when_a_prompt_came_between_working_and_idle()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Working)]);
        var prompt = watch.Observe([S("a", SessionState.NeedsYou)]);
        var idle = watch.Observe([S("a", SessionState.Idle)]);

        await Assert.That(prompt).IsNull();
        await Assert.That(idle!.Reason).IsEqualTo(WaitReason.Done);
    }

    [Test]
    public async Task Done_fires_once_per_turn()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Working)]);
        watch.Observe([S("a", SessionState.Idle)]);

        await Assert.That(watch.Observe([S("a", SessionState.Idle)])).IsNull();
    }

    [Test]
    public async Task A_stale_idle_is_not_done()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Working)]);

        await Assert.That(watch.Observe([Stale("a")])).IsNull();
    }

    [Test]
    public async Task A_stale_idle_then_the_real_end_is_done()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Working)]);
        var quiet = watch.Observe([Stale("a")]);
        var ended = watch.Observe([S("a", SessionState.Idle)]);

        await Assert.That(quiet).IsNull();
        await Assert.That(ended!.Reason).IsEqualTo(WaitReason.Done);
    }

    [Test]
    public async Task A_stale_idle_then_working_again_then_idle_is_done_once()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Working)]);
        watch.Observe([Stale("a")]);
        watch.Observe([S("a", SessionState.Working)]);
        var ended = watch.Observe([S("a", SessionState.Idle)]);
        var again = watch.Observe([S("a", SessionState.Idle)]);

        await Assert.That(ended!.Reason).IsEqualTo(WaitReason.Done);
        await Assert.That(again).IsNull();
    }

    [Test]
    public async Task A_session_first_seen_stale_never_fires_done()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([Stale("a")]);

        await Assert.That(watch.Observe([S("a", SessionState.Idle)])).IsNull();
    }

    static SessionSnapshot Stale(string id) => S(id, SessionState.Idle) with { Stale = true };

    [Test]
    public async Task The_same_id_under_another_agent_is_another_session()
    {
        var watch = new WaitWatch(WaitTarget.Done, null);

        watch.Observe([S("a", SessionState.Working, AgentKind.Codex)]);

        await Assert.That(watch.Observe([S("a", SessionState.Idle, AgentKind.Claude)])).IsNull();
    }

    [Test]
    public async Task Any_matches_either_and_takes_the_first_in_roster_order()
    {
        var watch = new WaitWatch(WaitTarget.Any, null);

        watch.Observe([S("w", SessionState.Working)]);
        var done = watch.Observe([S("w", SessionState.Idle)]);
        watch.Observe([S("w", SessionState.Working)]);
        var both = watch.Observe([S("n", SessionState.NeedsYou), S("w", SessionState.Idle)]);

        await Assert.That(done!.Reason).IsEqualTo(WaitReason.Done);
        await Assert.That(both!.Reason).IsEqualTo(WaitReason.NeedsYou);
        await Assert.That(both.Session.Id).IsEqualTo("n");
    }

    [Test]
    public async Task A_prefix_limits_matches_to_ids_that_start_with_it()
    {
        var watch = new WaitWatch(WaitTarget.NeedsYou, "0b1c");

        var other = watch.Observe([S("ffff-1", SessionState.NeedsYou)]);
        var mine = watch.Observe([S("ffff-1", SessionState.NeedsYou), S("0b1c-2", SessionState.NeedsYou)]);

        await Assert.That(other).IsNull();
        await Assert.That(mine!.Session.Id).IsEqualTo("0b1c-2");
    }

    [Test]
    public async Task A_prefix_that_matches_nothing_yet_just_keeps_waiting()
    {
        var watch = new WaitWatch(WaitTarget.Any, "zz");

        await Assert.That(watch.Observe([])).IsNull();
        await Assert.That(watch.Observe([S("a", SessionState.NeedsYou)])).IsNull();
    }

    [Test]
    public async Task A_prefix_shared_by_two_sessions_matches_whichever_comes_first()
    {
        var watch = new WaitWatch(WaitTarget.NeedsYou, "ab");

        var match = watch.Observe([S("ab-2", SessionState.NeedsYou), S("ab-1", SessionState.NeedsYou)]);

        await Assert.That(match!.Session.Id).IsEqualTo("ab-2");
    }
}
