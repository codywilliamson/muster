using Muster.Sessions;
using Muster.Sessions.Antigravity;
using static Muster.Tests.Antigravity.AntigravityTestClock;

namespace Muster.Tests.Antigravity;

public class AntigravityStateTests
{
    static SessionSnapshot ScanOne(TempDir dir) => new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single();

    [Test]
    public async Task Idle_status_is_idle_since_the_last_write()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(120), lastInput: Ago(600));

        var session = ScanOne(dir);

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(Ago(120));
        await Assert.That(session.LastActivityAt).IsEqualTo(Ago(120));
    }

    [Test]
    public async Task Running_status_is_working_since_the_last_prompt()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(5), SummaryDbFile.RUNNING, lastInput: Ago(90));

        var session = ScanOne(dir);

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
        await Assert.That(session.StateSince).IsEqualTo(Ago(90));
    }

    [Test]
    [Arguments("CASCADE_RUN_STATUS_BUSY")]
    [Arguments("CASCADE_RUN_STATUS_CANCELING")]
    public async Task Other_busy_statuses_are_working(string status)
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(5), status);

        await Assert.That(ScanOne(dir).State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Running_status_with_no_write_for_too_long_goes_idle_at_the_last_write()
    {
        using var dir = TempDir.Create();
        var lastWrite = NOW - AntigravitySessionSource.WORKING_STALE_AFTER - TimeSpan.FromSeconds(1);
        new SummaryDbFile(dir).Row("c1", lastWrite, SummaryDbFile.RUNNING, lastInput: lastWrite.AddMinutes(-1));

        var session = ScanOne(dir);

        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.StateSince).IsEqualTo(lastWrite);
    }

    [Test]
    public async Task Running_status_with_no_write_for_too_long_is_stale()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", NOW - AntigravitySessionSource.WORKING_STALE_AFTER - TimeSpan.FromSeconds(1), SummaryDbFile.RUNNING);

        await Assert.That(ScanOne(dir).Stale).IsTrue();
    }

    [Test]
    public async Task Idle_status_quiet_for_a_long_time_is_not_stale()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(3600));

        await Assert.That(ScanOne(dir).Stale).IsFalse();
    }

    [Test]
    public async Task Unknown_status_quiet_for_a_long_time_is_not_stale()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(3600), "");

        await Assert.That(ScanOne(dir).Stale).IsFalse();
    }

    [Test]
    public async Task Killed_conversation_is_not_stale()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(3600), SummaryDbFile.RUNNING, killed: true);

        await Assert.That(ScanOne(dir).Stale).IsFalse();
    }

    [Test]
    public async Task Killed_conversation_is_never_working()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(5), SummaryDbFile.RUNNING, killed: true);

        await Assert.That(ScanOne(dir).State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    [Arguments("", 10, SessionState.Working)]
    [Arguments("CASCADE_RUN_STATUS_SOMETHING_NEW", 10, SessionState.Working)]
    [Arguments("", 60, SessionState.Idle)]
    public async Task Unknown_status_falls_back_to_how_recent_the_write_is(string status, int secondsAgo, SessionState expected)
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(secondsAgo), status);

        await Assert.That(ScanOne(dir).State).IsEqualTo(expected);
    }

    [Test]
    public async Task Never_reports_needs_you()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir)
            .Row("c1", Ago(5), SummaryDbFile.RUNNING)
            .Row("c2", Ago(5), "CASCADE_RUN_STATUS_WAITING")
            .Row("c3", Ago(5));

        var states = new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Select(s => s.State);

        await Assert.That(states).DoesNotContain(SessionState.NeedsYou);
    }

    [Test]
    public async Task Subagents_fold_into_the_parent_and_only_working_ones_count()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir)
            .Row("parent", Ago(30), SummaryDbFile.RUNNING)
            .Row("child-a", Ago(5), SummaryDbFile.RUNNING, agentName: "research", parentId: "parent")
            .Row("child-b", Ago(5), SummaryDbFile.RUNNING, agentName: "research", parentId: "parent")
            .Row("child-c", Ago(200), agentName: "review", parentId: "parent");

        var session = ScanOne(dir);

        await Assert.That(session.Id).IsEqualTo("parent");
        await Assert.That(session.Subagents).IsEqualTo(2);
    }

    [Test]
    public async Task Subagents_are_listed_by_agent_name_with_killed_ones_idle()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir)
            .Row("parent", Ago(30), SummaryDbFile.RUNNING)
            .Row("child-a", Ago(5), SummaryDbFile.RUNNING, agentName: "browser check", parentId: "parent")
            .Row("child-k", Ago(4), SummaryDbFile.RUNNING, agentName: "killed one", parentId: "parent", killed: true)
            .Row("child-t", Ago(200), title: "titled helper", parentId: "parent")
            .Row("grandchild", Ago(6), SummaryDbFile.RUNNING, agentName: "nested", parentId: "child-a");

        var session = ScanOne(dir);

        await Assert.That(session.Children.Select(c => c.Id)).IsEquivalentTo(
            ["child-a", "grandchild", "child-k", "child-t"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(session.Children[0].Title).IsEqualTo("browser check");
        await Assert.That(session.Children[0].State).IsEqualTo(SessionState.Working);
        await Assert.That(session.Children[2].State).IsEqualTo(SessionState.Idle);
        await Assert.That(session.Children[3].Title).IsEqualTo("titled helper");
        await Assert.That(session.Children.All(c => c.Activity is null && c.StartedAt is null)).IsTrue();
        await Assert.That(session.Subagents).IsEqualTo(2);
    }

    [Test]
    public async Task Unknown_fields_are_null()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(5));

        var session = ScanOne(dir);

        await Assert.That(session.Agent).IsEqualTo(AgentKind.Antigravity);
        await Assert.That(session.Model).IsNull();
        await Assert.That(session.Branch).IsNull();
        await Assert.That(session.Activity).IsNull();
        await Assert.That(session.ContextTokens).IsNull();
        await Assert.That(session.Pid).IsNull();
        await Assert.That(session.Entrypoint).IsNull();
    }

    [Test]
    public async Task Cli_source_becomes_the_entrypoint()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(5), source: "CORTEX_TRAJECTORY_SOURCE_CLI");

        await Assert.That(ScanOne(dir).Entrypoint).IsEqualTo("cli");
    }
}
