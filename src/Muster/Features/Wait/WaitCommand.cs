using Muster.Sessions;
using Muster.Shared;
using Muster.Shared.Output;

namespace Muster.Features.Wait;

public sealed record WaitOptions(WaitTarget For, string? SessionPrefix, TimeSpan? Timeout);

// polls like serve does, in this process, and exits on the first session that does what was asked for
public sealed class WaitCommand(RunContext run)
{
    public async Task<ExitCode> RunAsync(WaitOptions options, CancellationToken ct)
    {
        var clock = run.Env.Clock;
        var roster = CliMachineRoster.Create(run.Env);
        var watch = new WaitWatch(options.For, options.SessionPrefix);
        var started = clock.GetTimestamp();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            roster.Poll();
            if (watch.Observe(roster.Current.Sessions) is { } match)
            {
                WaitWriters.For(run.Mode, clock).Write(match, run.Elapsed);
                run.Summary = $"{WaitWriters.Wire(match.Reason)} {StateNames.Wire(match.Session.Agent)} {PlainField.Format(match.Session.Project)}";
                return ExitCode.Success;
            }

            var pause = SessionRoster.POLL_INTERVAL;
            if (options.Timeout is { } timeout)
            {
                var left = timeout - clock.GetElapsedTime(started);
                if (left <= TimeSpan.Zero)
                {
                    throw new MusterException(
                        $"timed out after {Durations.Format(timeout)} waiting for {WaitTargets.Flag(options.For)}", $"try: {AppInfo.NAME} ls", ExitCode.TimedOut);
                }

                pause = left < pause ? left : pause;
            }

            await Task.Delay(pause, clock, ct);
        }
    }
}
