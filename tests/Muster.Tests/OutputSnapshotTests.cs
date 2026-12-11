namespace Muster.Tests;

// plain and json output of every command, as the exact text an agent or a log would see.
// SessionSources is wired by the merge, so in here ls always sees an empty machine
public class OutputSnapshotTests
{
    static string Skipped(string agent, string variable, params string[] defaultPath) =>
        $"- {agent} (skipped: not found at {Path.Combine([TestEnv.NO_HOME, .. defaultPath])}, set {variable} if it lives elsewhere)";

    static readonly string SkippedCodex = Skipped("codex", "MUSTER_CODEX_DIR", ".codex");
    static readonly string SkippedAntigravity = Skipped("antigravity", "MUSTER_ANTIGRAVITY_DIR", ".gemini", "antigravity");
    static readonly string SkippedOpencode = Skipped("opencode", "MUSTER_OPENCODE_DIR", ".local", "share", "opencode");
    static readonly string SkippedCursor = Skipped("cursor", "MUSTER_CURSOR_DIR", "appdata", "Cursor");
    static readonly string SkippedGrok = Skipped("grok", "MUSTER_GROK_DIR", ".grok");

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_plain_on_an_empty_machine()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "ls");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stderr).IsEmpty();
        await Assert.That(run.Stdout.Lf()).IsEqualTo("sessions 0\n");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_json_on_an_empty_machine()
    {
        var clock = new FixedClock(Sessions.T0);
        var run = await InProcess.RunAsync(TestEnv.Create("/work", clock, stdoutRedirected: true), "ls", "--json");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stdout.Lf()).IsEqualTo("""{"generated_at":"2026-12-09T15:00:00Z","sources":[{"agent":"claude","status":"absent","sessions":0,"skipped":0},{"agent":"codex","status":"absent","sessions":0,"skipped":0},{"agent":"antigravity","status":"absent","sessions":0,"skipped":0},{"agent":"opencode","status":"absent","sessions":0,"skipped":0},{"agent":"cursor","status":"absent","sessions":0,"skipped":0},{"agent":"grok","status":"absent","sessions":0,"skipped":0}],"sessions":[]}""" + "\n");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Ls_agent_footer_counts_sessions()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "ls", "--agent");

        await Assert.That(Normalize.Text(run.Stderr)).IsEqualTo("ls: 0 sessions, 0 need you, <t>\n");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Bad_port_is_one_line_and_a_next_command()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "serve", "--port", "lots");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stdout).IsEmpty();
        await Assert.That(run.Stderr.Lf()).IsEqualTo("""
            muster: invalid port 'lots'
              try: muster serve --port 4590

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task A_bare_serve_flag_routes_to_serve()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "--port", "0");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stderr).Contains("invalid port '0'");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Bad_host_is_a_usage_error()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "serve", "--host", "not a host");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stderr).Contains("host 'not a host' is not an ip address");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Bad_allow_host_is_a_usage_error()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "serve", "--allow-host", "mybox:4590");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stderr).Contains("--allow-host 'mybox:4590' is not a host name");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Doctor_plain_with_one_agent_dir()
    {
        using var claude = TempDir.Create();
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true, ("MUSTER_CLAUDE_DIR", claude.Path)), "doctor");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Normalize.Text(run.Stdout)).IsEqualTo($"""
            doctor
            ok claude (<t>)  <version>
            {SkippedCodex}
            {SkippedAntigravity}
            {SkippedOpencode}
            {SkippedCursor}
            {SkippedGrok}
            ok sessions (<t>)  <version>
            done: all checks passed (<t>)

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Doctor_fails_when_no_agent_dir_exists()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "doctor");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(Normalize.Text(run.Stdout)).IsEqualTo($"""
            doctor
            {Skipped("claude", "MUSTER_CLAUDE_DIR", ".claude")}
            {SkippedCodex}
            {SkippedAntigravity}
            {SkippedOpencode}
            {SkippedCursor}
            {SkippedGrok}
            FAILED sessions (<t>)
            failed: 1 problem found (<t>)

            """.Lf());
        await Assert.That(run.Stderr.Lf()).IsEqualTo("""
            muster: found no agent directory to read
              fix: set MUSTER_CLAUDE_DIR, MUSTER_CODEX_DIR, MUSTER_ANTIGRAVITY_DIR, MUSTER_OPENCODE_DIR, MUSTER_CURSOR_DIR or MUSTER_GROK_DIR to where your agent keeps its files

            """.Lf());
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Doctor_json_counts_sessions()
    {
        using var claude = TempDir.Create();
        using var codex = TempDir.Create();
        var env = TestEnv.Create(stdoutRedirected: true, ("MUSTER_CLAUDE_DIR", claude.Path), ("MUSTER_CODEX_DIR", codex.Path));
        var run = await InProcess.RunAsync(env, "doctor", "--json");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        var lines = run.Stdout.Lf().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(8);
        await Assert.That(lines[6]).Contains("\"detail\":\"no live sessions\"");
        await Assert.That(Normalize.Json(lines[7])).IsEqualTo("""{"event":"done","ok":true,"summary":"all checks passed","ms":0}""");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    public async Task Version_has_the_rid()
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), "--version");

        await Assert.That(run.Stdout.Trim()).Matches(@"^0\.0\.0 \([a-z0-9.-]+\)$");
    }

    [Test, NotInParallel(InProcess.CONSOLE)]
    [Arguments("serve")]
    [Arguments("ls")]
    [Arguments("wait")]
    [Arguments("doctor")]
    public async Task Every_command_help_ends_with_examples_and_exit_codes(string command)
    {
        var run = await InProcess.RunAsync(TestEnv.Create(stdoutRedirected: true), command, "--help");
        var text = run.Stdout.Lf();

        await Assert.That(text).Contains($"Examples:\n  muster {command}");
        await Assert.That(text.TrimEnd()).EndsWith("Exit codes: 0 ok, 1 failed, 2 usage, 3 cancelled, 4 declined, 5 timed out");
    }
}
