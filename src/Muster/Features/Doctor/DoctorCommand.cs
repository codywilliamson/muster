using Muster.Sessions;
using Muster.Shared;
using Muster.Shared.Output;

namespace Muster.Features.Doctor;

public sealed record DoctorOptions;

// answers "why is my dashboard empty": which agent dirs exist and what one scan finds in them.
// a missing dir is a skip, because most people use one or two agents; finding none is the failure
public sealed class DoctorCommand(RunContext run)
{
    public async Task<ExitCode> RunAsync(DoctorOptions options, CancellationToken ct)
    {
        var env = run.Env;
        var reporter = run.Reporter;
        reporter.Title("doctor", []);

        var checklist = new Checklist(reporter);
        var dirs = AgentDirs.All(env.GetVariable, env.HomeDirectory, env.AppDataDirectory);
        foreach (var dir in dirs)
        {
            await checklist.CheckAsync(Label(dir), scope => ReportDir(scope, dir));
        }

        var found = dirs.Count(dir => Directory.Exists(dir.Path));
        await checklist.CheckAsync("sessions", scope => CountSessions(scope, found));

        var ok = checklist.Problems == 0;
        var headline = ok ? "all checks passed" : $"{Durations.Plural(checklist.Problems, "problem")} found";
        run.Summary = headline;
        reporter.Finish(ok, headline, run.Elapsed);
        return ok ? ExitCode.Success : ExitCode.Failed;
    }

    static string Label(AgentDir dir) =>
        dir.Label is null ? StateNames.Wire(dir.Agent) : $"{StateNames.Wire(dir.Agent)} {dir.Label}";

    static Task ReportDir(StepScope scope, AgentDir dir)
    {
        if (!Directory.Exists(dir.Path))
        {
            scope.Skip($"not found at {dir.Path}, set {dir.OverrideVariable} if it lives elsewhere");
            return Task.CompletedTask;
        }

        scope.Detail = dir.Path;
        return Task.CompletedTask;
    }

    Task CountSessions(StepScope scope, int found)
    {
        if (found == 0)
        {
            var names = AgentDirs.AgentOverrides(run.Env.GetVariable, run.Env.HomeDirectory, run.Env.AppDataDirectory);
            throw new MusterException("found no agent directory to read",
                $"fix: set {string.Join(", ", names.Take(names.Count - 1))} or {names[^1]} to where your agent keeps its files");
        }

        var roster = MachineRoster.Create(run.Env);
        roster.Poll();
        var sessions = roster.Current.Sessions;
        var perAgent = sessions.GroupBy(s => s.Agent).OrderBy(g => g.Key).Select(g => $"{g.Count()} {StateNames.Wire(g.Key)}");
        var needsYou = sessions.Count(s => s.State == SessionState.NeedsYou);
        scope.Detail = sessions.Count == 0 ? "no live sessions" : $"{string.Join(", ", perAgent)}, {needsYou} need you";
        if (roster.SourceFailures > 0)
        {
            scope.Note($"{Durations.Plural(roster.SourceFailures, "source")} failed to scan, run again to see if it persists");
        }
        return Task.CompletedTask;
    }
}
