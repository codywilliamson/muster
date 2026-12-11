using Muster.Features.List;
using Muster.Sessions;

namespace Muster.Tests;

// pretty ls rendered into a fixed-width buffer
public class PrettyOutputTests
{
    static readonly Roster Sample = new(Sessions.T0, [],
    [
        Sessions.Make("n", SessionState.NeedsYou, stateMinutesAgo: 2, project: "relay") with { Branch = "fix/relay", Activity = "Bash: git push" },
        Sessions.Make("w", SessionState.Working, stateMinutesAgo: 0, agent: AgentKind.Codex, project: "ranker") with { Branch = "perf/bench", Activity = "Edit: Ranker.cs" },
        Sessions.Make("i", SessionState.Idle, stateMinutesAgo: 180, project: "infra") with { Branch = null, Activity = null, Title = "tidy dns records" },
    ]);

    static void Write(Roster roster) => new ListPrettyWriter(new FixedClock(Sessions.T0)).Write(roster, TimeSpan.Zero);

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_at_80_columns()
    {
        using var terminal = FakeTerminal.Open(80);

        Write(Sample);

        await Assert.That(string.Join('\n', terminal.Out.Split('\n').Select(l => l.TrimEnd()))).IsEqualTo("""
            state        project  branch      agent    age  activity
            ● needs you  relay    fix/relay   claude    2m  Bash: git push
              └ resume: claude --resume n
            ● working    ranker   perf/bench  codex     0s  Edit: Ranker.cs
            ○ idle       infra    -           claude    3h  tidy dns records

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_names_a_failing_source_under_the_table()
    {
        using var terminal = FakeTerminal.Open(80);

        Write(Sample with { Sessions = [Sample.Sessions[2]], Sources = [new(AgentKind.Claude, SourceHealth.Ok, 1, 0), new(AgentKind.Codex, SourceHealth.Failing, 0, 0), new(AgentKind.Grok, SourceHealth.Absent, 0, 0)] });

        await Assert.That(string.Join('\n', terminal.Out.Split('\n').Select(l => l.TrimEnd()))).IsEqualTo("""
            state        project  branch  agent    age  activity
            ○ idle       infra    -       claude    3h  tidy dns records
            ! codex scans are failing, its rows are the last good ones

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_names_a_degraded_source_and_how_many_files_it_could_not_read()
    {
        using var terminal = FakeTerminal.Open(80);

        Write(Sample with { Sessions = [Sample.Sessions[2]], Sources = [new(AgentKind.Codex, SourceHealth.Degraded, 1, 2), new(AgentKind.Grok, SourceHealth.Degraded, 1, 1)] });

        await Assert.That(string.Join('\n', terminal.Out.Split('\n').Select(l => l.TrimEnd()))).IsEqualTo("""
            state        project  branch  agent    age  activity
            ○ idle       infra    -       claude    3h  tidy dns records
            ! codex has 2 unreadable files, some sessions may be missing
            ! grok has 1 unreadable file, some sessions may be missing

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_lists_working_children_under_their_parent_and_counts_the_finished()
    {
        using var terminal = FakeTerminal.Open(80);
        var children = new ChildSession[]
        {
            new("k1", "scan the repo", SessionState.Working, "Grep: todo", Sessions.T0.AddMinutes(-3)),
            new("k2", "write notes", SessionState.Idle, null, null),
            new("k3", "review", SessionState.Idle, null, null),
        };
        var roster = Sample with { Sessions = [Sample.Sessions[1] with { Children = children }, Sample.Sessions[2]] };

        Write(roster);

        await Assert.That(string.Join('\n', terminal.Out.Split('\n').Select(l => l.TrimEnd()))).IsEqualTo("""
            state        project  branch      agent    age  activity
            ● working    ranker   perf/bench  codex     0s  Edit: Ranker.cs
              └ ● scan the repo  Grep: todo
              └ +2 finished
            ○ idle       infra    -           claude    3h  tidy dns records

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_widens_the_agent_column_for_long_names()
    {
        using var terminal = FakeTerminal.Open(80);
        var roster = Sample with { Sessions = [.. Sample.Sessions, Sessions.Make("a", SessionState.Idle, 300, AgentKind.Antigravity, "site") with { Branch = null, Activity = null, Title = "t" }] };

        Write(roster);

        var lines = terminal.Out.Split('\n');
        await Assert.That(lines[0]).Contains("agent         age");
        await Assert.That(lines[5]).Contains("antigravity    5h");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_cuts_long_activity_instead_of_wrapping()
    {
        using var terminal = FakeTerminal.Open(60);
        var roster = Sample with { Sessions = [Sample.Sessions[0] with { Activity = "Bash: " + new string('x', 200) }] };

        Write(roster);

        await Assert.That(terminal.Out.Split('\n').Max(l => l.Length)).IsLessThan(60);
        await Assert.That(terminal.Out).Contains("…");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_colors_the_state_glyph()
    {
        using var terminal = FakeTerminal.Open(80);

        Write(Sample);

        await Assert.That(terminal.RawOut).Contains("\u001b[");
        await Assert.That(terminal.RawOut).Contains("33");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_on_an_empty_machine_says_so_in_one_line()
    {
        using var terminal = FakeTerminal.Open(80);

        Write(new Roster(Sessions.T0, [], []));

        await Assert.That(terminal.Out.Lf()).IsEqualTo("no live agent sessions right now\n");
    }
}
