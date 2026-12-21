using Muster.Sessions;
using Muster.Shared;
using Muster.Shared.Output;

namespace Muster.Features.List;

public sealed record ListOptions;

// one scan of every agent, printed once
public sealed class ListCommand(RunContext run)
{
    public Task<ExitCode> RunAsync(ListOptions options, CancellationToken ct)
    {
        var roster = CliMachineRoster.Create(run.Env);
        roster.Poll();
        var current = roster.Current;
        ListWriters.For(run.Mode, run.Env.Clock).Write(current, run.Elapsed);

        var needsYou = current.Sessions.Count(s => s.State == SessionState.NeedsYou);
        run.Summary = $"{Durations.Plural(current.Sessions.Count, "session")}, {needsYou} need you";
        return Task.FromResult(ExitCode.Success);
    }
}
