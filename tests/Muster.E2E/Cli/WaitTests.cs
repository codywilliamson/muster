using System.Diagnostics;
using System.Text.Json;
using Muster.E2E.Harness;

namespace Muster.E2E.Cli;

// `muster wait` on the published exe: it has to notice a session file changing and get out fast
public class WaitTests
{
    // the target from the spec: exit within this long of the session file changing
    static readonly TimeSpan EXIT_BUDGET = TimeSpan.FromSeconds(3);
    // long enough for the exe to start and take its first looks, and just past a poll,
    // so the change sits for nearly the whole poll interval: close to the slowest case
    static readonly TimeSpan SETTLE = TimeSpan.FromMilliseconds(2100);
    // done only counts a session wait has seen working, so a slow cold start must not eat the busy state
    static readonly TimeSpan SETTLE_UNTIL_SEEN_WORKING = TimeSpan.FromMilliseconds(5100);
    const string ONE_AT_A_TIME = nameof(WaitTests);

    [Test, NotInParallel(ONE_AT_A_TIME)]
    public async Task Wait_exits_zero_within_three_seconds_of_a_session_starting_to_need_you()
    {
        using var home = FakeHome.Create();
        ClaudeRegistry.Write(home, ClaudeRegistry.BUSY);
        using var process = Process.Start(MusterProcess.StartInfo(["wait", "--json", "--timeout", "20s"], environment: home.Environment))!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await Task.Delay(SETTLE);
        var stillWaiting = !process.HasExited;

        var written = Stopwatch.StartNew();
        ClaudeRegistry.Write(home, ClaudeRegistry.WAITING);
        using var cts = new CancellationTokenSource(MusterProcess.Timeout);
        await process.WaitForExitAsync(cts.Token);
        var took = written.Elapsed;
        Console.WriteLine($"wait exit after the write: {took.TotalMilliseconds:0}ms");

        await Assert.That(stillWaiting).IsTrue();
        await Assert.That(process.ExitCode).IsEqualTo(0);
        await Assert.That(took).IsLessThan(EXIT_BUDGET);
        await Assert.That(await stderr).IsEmpty();
        var lines = (await stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await Assert.That(lines.Length).IsEqualTo(1);
        var line = JsonDocument.Parse(lines[0]).RootElement;
        await Assert.That(line.GetProperty("reason").GetString()).IsEqualTo("needs_you");
        var session = line.GetProperty("session");
        await Assert.That(session.GetProperty("id").GetString()).IsEqualTo(ClaudeRegistry.SESSION_ID);
        await Assert.That(session.GetProperty("state").GetString()).IsEqualTo("needs_you");
        await Assert.That(session.GetProperty("resume_command").GetString()).IsEqualTo("claude --resume " + ClaudeRegistry.SESSION_ID);
    }

    [Test, NotInParallel(ONE_AT_A_TIME)]
    public async Task Wait_for_done_exits_zero_when_a_working_session_goes_idle()
    {
        using var home = FakeHome.Create();
        ClaudeRegistry.Write(home, ClaudeRegistry.BUSY);
        using var process = Process.Start(MusterProcess.StartInfo(["wait", "--for", "done", "--plain", "--timeout", "20s"], environment: home.Environment))!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await Task.Delay(SETTLE_UNTIL_SEEN_WORKING);

        var written = Stopwatch.StartNew();
        ClaudeRegistry.Write(home, ClaudeRegistry.IDLE);
        using var cts = new CancellationTokenSource(MusterProcess.Timeout);
        await process.WaitForExitAsync(cts.Token);
        var took = written.Elapsed;

        await Assert.That(process.ExitCode).IsEqualTo(0);
        await Assert.That(took).IsLessThan(EXIT_BUDGET);
        await Assert.That(await stderr).IsEmpty();
        var lines = (await stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await Assert.That(lines[0]).IsEqualTo("wait done");
        await Assert.That(lines[1]).StartsWith("session idle claude demo-app - ");
        await Assert.That(lines[2]).IsEqualTo("resume claude --resume " + ClaudeRegistry.SESSION_ID);
    }

    [Test, NotInParallel(ONE_AT_A_TIME)]
    public async Task Wait_times_out_with_exit_5_when_nothing_matches()
    {
        using var home = FakeHome.Create();
        ClaudeRegistry.Write(home, ClaudeRegistry.BUSY);
        var clock = Stopwatch.StartNew();

        var run = await MusterProcess.RunAsync(["wait", "--timeout", "2s"], agent: true, home.Environment);

        await Assert.That(run.ExitCode).IsEqualTo(5);
        await Assert.That(clock.Elapsed).IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(2));
        await Assert.That(run.Stdout).IsEmpty();
        await Assert.That(run.Stderr).Contains("muster: timed out after 2.0s waiting for needs-you");
        await Assert.That(run.Stderr).Contains("  try: muster ls");
    }

    [Test, NotInParallel(ONE_AT_A_TIME)]
    public async Task Wait_with_a_session_prefix_ignores_other_sessions()
    {
        using var home = FakeHome.Create();
        ClaudeRegistry.Write(home, ClaudeRegistry.WAITING);

        var other = await MusterProcess.RunAsync(["wait", "--session", "ffff", "--timeout", "1s"], agent: false, home.Environment);
        var mine = await MusterProcess.RunAsync(["wait", "--session", "3333", "--timeout", "5s"], agent: false, home.Environment);

        await Assert.That(other.ExitCode).IsEqualTo(5);
        await Assert.That(mine.ExitCode).IsEqualTo(0);
        await Assert.That(mine.Lines[0]).IsEqualTo("wait needs_you");
    }

    [Test, NotInParallel(ONE_AT_A_TIME)]
    public async Task A_bad_timeout_is_a_usage_error()
    {
        var run = await MusterProcess.RunAsync("wait", "--timeout", "soon");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stderr).Contains("  try: muster wait --timeout 10m");
    }

    [Test, NotInParallel(ONE_AT_A_TIME)]
    public async Task Ls_json_lists_every_source_as_ok_on_a_fake_home()
    {
        using var home = FakeHome.Create();
        var run = await MusterProcess.RunAsync(["ls", "--json"], agent: false, home.Environment);

        var sources = JsonDocument.Parse(run.Lines[0]).RootElement.GetProperty("sources").EnumerateArray().ToArray();
        await Assert.That(sources.Select(s => s.GetProperty("agent").GetString()!)).IsEquivalentTo(
            ["claude", "codex", "antigravity", "opencode", "cursor", "grok"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(sources.All(s => s.GetProperty("status").GetString() == "ok" && s.GetProperty("sessions").GetInt32() == 0 && s.GetProperty("skipped").GetInt32() == 0)).IsTrue();
        await Assert.That(sources.All(s => s.EnumerateObject().Count() == 4)).IsTrue();
    }
}
