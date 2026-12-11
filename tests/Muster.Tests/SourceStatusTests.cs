using Muster.Sessions;

namespace Muster.Tests;

public class SourceStatusTests
{
    static readonly HashSet<AgentKind> Missing = [];

    static (SessionRoster Roster, FakeSource Claude, FakeSource Codex) Create()
    {
        var claude = new FakeSource(AgentKind.Claude);
        var codex = new FakeSource(AgentKind.Codex);
        return (new SessionRoster([claude, codex], new FixedClock(Sessions.T0), agent => !Missing.Contains(agent)), claude, codex);
    }

    [Before(Test)]
    public void Reset() => Missing.Clear();

    [Test, NotInParallel(nameof(SourceStatusTests))]
    public async Task A_found_source_that_scans_is_ok_with_its_session_count()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        claude.Sessions.Add(Sessions.Make("c2"));

        roster.Poll();

        await Assert.That(roster.Current.Sources).IsEquivalentTo(
            [new SourceStatus(AgentKind.Claude, SourceHealth.Ok, 2), new SourceStatus(AgentKind.Codex, SourceHealth.Ok, 0)],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test, NotInParallel(nameof(SourceStatusTests))]
    public async Task A_source_whose_scan_threw_is_failing_and_keeps_its_last_count()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        roster.Poll();

        claude.Fail = true;
        var changed = roster.Poll();

        await Assert.That(changed).IsTrue();
        await Assert.That(roster.Current.Sources[0]).IsEqualTo(new SourceStatus(AgentKind.Claude, SourceHealth.Failing, 1));
    }

    [Test, NotInParallel(nameof(SourceStatusTests))]
    public async Task A_failing_source_is_ok_again_after_one_good_scan()
    {
        var (roster, claude, _) = Create();
        claude.Fail = true;
        roster.Poll();

        claude.Fail = false;
        roster.Poll();

        await Assert.That(roster.Current.Sources[0].Status).IsEqualTo(SourceHealth.Ok);
    }

    [Test, NotInParallel(nameof(SourceStatusTests))]
    public async Task A_source_past_the_failure_limit_counts_zero_sessions()
    {
        var (roster, claude, _) = Create();
        claude.Sessions.Add(Sessions.Make("c1"));
        roster.Poll();

        claude.Fail = true;
        for (var i = 0; i < SessionRoster.FAILED_POLLS_BEFORE_DROP; i++)
        {
            roster.Poll();
        }

        await Assert.That(roster.Current.Sources[0]).IsEqualTo(new SourceStatus(AgentKind.Claude, SourceHealth.Failing, 0));
    }

    [Test, NotInParallel(nameof(SourceStatusTests))]
    public async Task A_missing_directory_is_absent_even_when_the_scan_throws()
    {
        var (roster, claude, codex) = Create();
        Missing.Add(AgentKind.Claude);
        Missing.Add(AgentKind.Codex);
        codex.Fail = true;

        roster.Poll();

        await Assert.That(roster.Current.Sources.Select(s => s.Status)).IsEquivalentTo([SourceHealth.Absent, SourceHealth.Absent]);
    }

    [Test, NotInParallel(nameof(SourceStatusTests))]
    public async Task A_status_change_alone_signals_a_change_and_a_steady_status_does_not()
    {
        var (roster, claude, _) = Create();
        roster.Poll();
        var next = roster.NextChange;

        var steady = roster.Poll();
        claude.Fail = true;
        var turnedFailing = roster.Poll();

        await Assert.That(steady).IsFalse();
        await Assert.That(turnedFailing).IsTrue();
        await Assert.That(next.IsCompleted).IsTrue();
        await Assert.That(roster.Poll()).IsFalse();
    }

    [Test]
    public async Task Without_a_directory_check_every_source_counts_as_found()
    {
        var roster = new SessionRoster([new FakeSource(AgentKind.Grok)], new FixedClock(Sessions.T0));

        roster.Poll();

        await Assert.That(roster.Current.Sources.Single()).IsEqualTo(new SourceStatus(AgentKind.Grok, SourceHealth.Ok, 0));
    }

    [Test]
    public async Task The_machine_sources_are_one_per_agent_kind_in_enum_order()
    {
        var sources = SessionSources.ForMachine(_ => null, TestEnv.NO_HOME, Path.Combine(TestEnv.NO_HOME, "appdata"));

        await Assert.That(sources.Select(s => s.Agent)).IsEquivalentTo(Enum.GetValues<AgentKind>(), TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
