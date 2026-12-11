using System.Text.Json;

namespace Muster.Tests.Wait;

// the wait command in this process, against a synthetic claude dir whose one session belongs to this test process
public class WaitOutputTests
{
    const string SESSION_ID = "22222222-aaaa-bbbb-cccc-000000000002";
    const string CLAUDE_OVERRIDE = "MUSTER_CLAUDE_DIR";

    static void Register(TempDir dir, string status)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        dir.Write($"sessions/{Environment.ProcessId}.json",
            $$"""{"pid":{{Environment.ProcessId}},"sessionId":"{{SESSION_ID}}","cwd":"/work/demo-app","startedAt":{{now}},"kind":"interactive","entrypoint":"cli","status":"{{status}}","updatedAt":{{now}},"statusUpdatedAt":{{now}}}""");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task A_session_that_needs_you_prints_at_once_in_plain_lines()
    {
        using var dir = TempDir.Create();
        Register(dir, "waiting");

        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true, (CLAUDE_OVERRIDE, dir.Path)), "wait", "--agent", "--timeout", "5s");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stdout.Lf()).IsEqualTo($"""
            wait needs_you
            session needs_you claude demo-app - 0s -
            resume claude --resume {SESSION_ID}

            """.Lf());
        await Assert.That(Normalize.Text(run.Stderr)).IsEqualTo("wait: needs_you claude demo-app, <t>\n");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Json_is_one_object_with_the_reason_and_the_session()
    {
        using var dir = TempDir.Create();
        Register(dir, "waiting");

        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true, (CLAUDE_OVERRIDE, dir.Path)), "wait", "--json", "--session", "2222");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stdout.Lf().TrimEnd('\n')).DoesNotContain("\n");
        var line = JsonDocument.Parse(run.Stdout).RootElement;
        await Assert.That(line.EnumerateObject().Select(p => p.Name)).IsEquivalentTo(["reason", "session"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(line.GetProperty("reason").GetString()).IsEqualTo("needs_you");
        await Assert.That(line.GetProperty("session").GetProperty("id").GetString()).IsEqualTo(SESSION_ID);
        await Assert.That(line.GetProperty("session").GetProperty("resume_command").GetString()).IsEqualTo("claude --resume " + SESSION_ID);
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task A_timeout_exits_5_with_one_line_and_a_next_command()
    {
        using var dir = TempDir.Create();
        Register(dir, "busy");

        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true, (CLAUDE_OVERRIDE, dir.Path)), "wait", "--timeout", "1s");

        await Assert.That(run.ExitCode).IsEqualTo(5);
        // a waiting second is long enough for a parallel test to print, so only wait's own lines are ruled out
        await Assert.That(run.Stdout).DoesNotContain("session");
        await Assert.That(run.Stderr.Lf()).IsEqualTo("""
            muster: timed out after 1.0s waiting for needs-you
              try: muster ls

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task A_timeout_in_json_mode_is_a_json_error_on_stderr()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "wait", "--json", "--for", "done", "--timeout", "1s");

        await Assert.That(run.ExitCode).IsEqualTo(5);
        // a waiting second is long enough for a parallel test to print, so only wait's own lines are ruled out
        await Assert.That(run.Stdout).DoesNotContain("session");
        await Assert.That(run.Stderr.Lf()).IsEqualTo("""{"error":"timed out after 1.0s waiting for done","hint":"try: muster ls","exit_code":5}""" + "\n");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    [Arguments("--for", "later")]
    [Arguments("--timeout", "soon")]
    public async Task A_bad_flag_value_is_a_usage_error_before_any_waiting(string flag, string value)
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "wait", flag, value);

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stdout).IsEmpty();
        await Assert.That(run.Stderr).Contains($"'{value}'");
        await Assert.That(run.Stderr).Contains("  try: muster wait ");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task An_empty_session_prefix_is_a_usage_error_not_a_match_for_everyone()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "wait", "--session", "", "--timeout", "1s");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stdout).IsEmpty();
        await Assert.That(run.Stderr).Contains("--session needs an id prefix");
    }
}
