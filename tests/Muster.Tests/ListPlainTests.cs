using Muster.Features.List;
using Muster.Shared.Output;
using Muster.Sessions;

namespace Muster.Tests;

public class ListPlainTests
{
    [Test]
    public async Task A_child_line_has_state_age_title_and_activity()
    {
        var child = new ChildSession("k1", "scan the repo", SessionState.Working, "Grep: todo", Sessions.T0.AddMinutes(-3));

        await Assert.That(SessionLines.Child(child, Sessions.T0)).IsEqualTo("""child working 3m "scan the repo" "Grep: todo" """.TrimEnd());
    }

    [Test]
    public async Task A_child_with_no_start_or_activity_uses_bare_dashes()
    {
        var child = new ChildSession("k1", "", SessionState.Idle, null, null);

        await Assert.That(SessionLines.Child(child, Sessions.T0)).IsEqualTo("""child idle - "" -""");
    }

    [Test]
    public async Task A_resume_line_is_the_word_and_the_command()
    {
        await Assert.That(SessionLines.Resume(Sessions.Make("abc-1"))).IsEqualTo("resume claude --resume abc-1");
        await Assert.That(SessionLines.Resume(Sessions.Make("abc-1", agent: AgentKind.Cursor))).IsNull();
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_plain_prints_nothing_for_the_trail()
    {
        TrailStep[] trail = [new(Sessions.T0.AddMinutes(-2), "Read: a.cs"), new(Sessions.T0.AddMinutes(-1), "Bash: dotnet test")];
        var roster = new Roster(Sessions.T0, [], [Sessions.Make("s1") with { Trail = trail }]);

        var run = await InProcess.CaptureAsync(() =>
        {
            ListWriters.For(OutputMode.Plain, new FixedClock(Sessions.T0)).Write(roster, TimeSpan.Zero);
            return Task.FromResult(0);
        });

        await Assert.That(run.Stdout.Lf()).IsEqualTo("""
            sessions 1
            session working claude demo main 1m "Bash: dotnet test"
            resume claude --resume s1

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_plain_puts_resume_after_the_children_and_failing_and_degraded_sources_last()
    {
        var child = new ChildSession("k1", "scan", SessionState.Idle, null, null);
        var roster = new Roster(Sessions.T0,
            [new(AgentKind.Claude, SourceHealth.Ok, 1, 0), new(AgentKind.Codex, SourceHealth.Failing, 2, 0), new(AgentKind.Cursor, SourceHealth.Absent, 0, 0), new(AgentKind.Grok, SourceHealth.Degraded, 3, 2)],
            [Sessions.Make("s1") with { Children = [child] }, Sessions.Make("s2", SessionState.Idle, agent: AgentKind.Cursor)]);

        var run = await InProcess.CaptureAsync(() =>
        {
            ListWriters.For(OutputMode.Plain, new FixedClock(Sessions.T0)).Write(roster, TimeSpan.Zero);
            return Task.FromResult(0);
        });

        await Assert.That(run.Stdout.Lf()).IsEqualTo("""
            sessions 2
            session working claude demo main 1m "Bash: dotnet test"
            child idle - scan -
            resume claude --resume s1
            session idle cursor demo main 1m "Bash: dotnet test"
            source failing codex 2
            source degraded grok 3

            """.Lf());
    }
}
