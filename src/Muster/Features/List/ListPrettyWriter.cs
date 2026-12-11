using Muster.Sessions;
using Muster.Shared.Output;
using XenoAtom.Terminal;

namespace Muster.Features.List;

// a compact aligned table, needs-you rows first. idle rows show the title dimmed where activity would be
sealed class ListPrettyWriter(TimeProvider clock) : IResultWriter<Roster>
{
    const int STATE_WIDTH = 11;
    const int PROJECT_MAX = 24;
    const int BRANCH_MAX = 28;
    const int AGE_WIDTH = 4;
    const string GAP = "  ";
    const string NO_BRANCH = "-";
    const string PROJECT = "project";
    const string BRANCH = "branch";
    const string AGENT = "agent";
    const string RESUME_PREFIX = "  └ resume: ";

    public void Write(Roster result, TimeSpan elapsed)
    {
        if (result.Sessions.Count == 0)
        {
            Terminal.WriteMarkupLine("[dim]no live agent sessions right now[/]");
            return;
        }

        var now = clock.GetUtcNow();
        // a column is as wide as its longest value or its header, whichever is longer
        var project = Math.Min(PROJECT_MAX, Math.Max(PROJECT.Length, result.Sessions.Max(s => s.Project.Length)));
        var branch = Math.Min(BRANCH_MAX, Math.Max(BRANCH.Length, result.Sessions.Max(s => (s.Branch ?? NO_BRANCH).Length)));
        var agent = Math.Max(AGENT.Length, result.Sessions.Max(s => StateNames.Wire(s.Agent).Length));
        var used = STATE_WIDTH + project + branch + agent + AGE_WIDTH + GAP.Length * 5;
        var activity = Terminal.Size.Columns - used - 1;

        Line($"[dim]{Cells("state", STATE_WIDTH, PROJECT, project, BRANCH, branch, AGENT, agent, "age")}{GAP}activity[/]");
        foreach (var s in result.Sessions)
        {
            var cells = Cells(StateNames.Human(s.State), STATE_WIDTH - 2, Fit(s.Project, project), project, Fit(s.Branch ?? NO_BRANCH, branch), branch,
                StateNames.Wire(s.Agent), agent, Durations.Short(now - s.StateSince));
            Line($"{StateGlyph.Markup(s.State)} {cells}{GAP}{Activity(s, activity)}");
            ListChildLines.Write(s.Children, Terminal.Size.Columns - 1);
            WriteResume(s, Terminal.Size.Columns - 1);
        }

        foreach (var source in result.Sources.Where(source => source.Status is SourceHealth.Failing or SourceHealth.Degraded))
        {
            var note = source.Status == SourceHealth.Failing
                ? "scans are failing, its rows are the last good ones"
                : $"has {source.Skipped} unreadable {(source.Skipped == 1 ? "file" : "files")}, some sessions may be missing";
            Line($"[yellow]![/] [dim]{StateNames.Wire(source.Agent)} {note}[/]");
        }
    }

    // only where the human has to go back to the session, and only whole: a cut command is worse than none
    static void WriteResume(SessionSnapshot s, int width)
    {
        if (s.State == SessionState.NeedsYou && s.ResumeCommand is { } command && RESUME_PREFIX.Length + command.Length <= width)
        {
            Line($"[dim]{RESUME_PREFIX}{MarkupText.Escape(command)}[/]");
        }
    }

    static string Cells(string state, int stateWidth, string project, int projectWidth, string branch, int branchWidth, string agent, int agentWidth, string age) =>
        MarkupText.Escape($"{state.PadRight(stateWidth)}{GAP}{project.PadRight(projectWidth)}{GAP}{branch.PadRight(branchWidth)}{GAP}{agent.PadRight(agentWidth)}{GAP}{age,AGE_WIDTH}");

    static string Activity(SessionSnapshot s, int width)
    {
        if (s.Activity is { Length: > 0 } activity)
        {
            return MarkupText.Escape(TextFit.KeepStart(activity, width));
        }
        return $"[dim]{MarkupText.Escape(TextFit.KeepStart(s.Title, width))}[/]";
    }

    // the string overload, so holes are markup we already escaped rather than auto-escaped text
    public static void Line(string markup) => Terminal.WriteMarkupLine(markup);

    static string Fit(string text, int width) => TextFit.KeepStart(text, width);
}
