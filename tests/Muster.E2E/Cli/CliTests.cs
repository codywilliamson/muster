using System.Text.Json;
using Muster.E2E.Harness;

namespace Muster.E2E.Cli;

// drives the published native exe, docs/specs/cli.md is the contract
public class CliTests
{
    const byte ESCAPE = 0x1b;

    [Test]
    public async Task Help_exits_zero_and_lists_the_commands()
    {
        var run = await MusterProcess.RunAsync("--help");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stdout).Contains("serve");
        await Assert.That(run.Stdout).Contains("ls");
        await Assert.That(run.Stdout).Contains("doctor");
        await Assert.That(run.Stdout).DoesNotContain("stats");
    }

    [Test]
    public async Task Version_prints_a_version()
    {
        var run = await MusterProcess.RunAsync("--version");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stdout.Trim()).Matches(@"^\d+\.\d+\.\d+ \([a-z0-9.-]+\)$");
    }

    [Test]
    public async Task Ls_json_on_a_fake_home_is_one_roster_object()
    {
        using var home = FakeHome.Create();
        var run = await MusterProcess.RunAsync(["ls", "--json"], agent: false, home.Environment);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Lines.Length).IsEqualTo(1);
        using var json = JsonDocument.Parse(run.Lines[0]);
        await Assert.That(json.RootElement.GetProperty("sessions").GetArrayLength()).IsEqualTo(0);
        await Assert.That(json.RootElement.GetProperty("generated_at").GetString()).Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$");
    }

    [Test]
    public async Task Ls_json_carries_the_trail_and_ls_plain_does_not_grow()
    {
        const int CALLS = 10;
        const int TRAIL_STEPS = 8;
        using var home = FakeHome.Create();
        ClaudeRegistry.Write(home, ClaudeRegistry.IDLE);
        ClaudeTranscript.Write(home, CALLS);

        var json = await MusterProcess.RunAsync(["ls", "--json"], agent: false, home.Environment);
        var plain = await MusterProcess.RunAsync(["ls", "--plain"], agent: false, home.Environment);

        await Assert.That(json.ExitCode).IsEqualTo(0);
        using var roster = JsonDocument.Parse(json.Lines[0]);
        var session = roster.RootElement.GetProperty("sessions")[0];
        var trail = session.GetProperty("trail").EnumerateArray().ToArray();
        await Assert.That(session.GetProperty("activity").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(session.EnumerateObject().Last().Name).IsEqualTo("trail");
        await Assert.That(trail.Select(step => step.GetProperty("text").GetString()!)).IsEquivalentTo(
            Enumerable.Range(CALLS - TRAIL_STEPS + 1, TRAIL_STEPS).Select(call => "Bash: " + ClaudeTranscript.Command(call)),
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var times = trail.Select(step => step.GetProperty("at").GetString()!).ToArray();
        await Assert.That(times.All(at => System.Text.RegularExpressions.Regex.IsMatch(at, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$"))).IsTrue();
        await Assert.That(times).IsEquivalentTo(times.Order(StringComparer.Ordinal), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(trail.All(step => step.EnumerateObject().Count() == 2)).IsTrue();
        await Assert.That(plain.Lines.Select(line => line.Split(' ')[0])).IsEquivalentTo(
            ["sessions", "session", "resume"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Ls_plain_has_no_escape_bytes()
    {
        using var home = FakeHome.Create();
        var run = await MusterProcess.RunAsync(["ls", "--plain"], agent: false, home.Environment);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Lines).Contains("sessions 0");
        await Assert.That(run.StdoutBytes.Contains(ESCAPE)).IsFalse();
    }

    [Test]
    public async Task Agent_env_prints_plain_output_and_a_summary_footer_on_stderr()
    {
        using var home = FakeHome.Create();
        var run = await MusterProcess.RunAsync(["ls"], agent: true, home.Environment);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.StdoutBytes.Contains(ESCAPE)).IsFalse();
        await Assert.That(run.Stderr.Contains((char)ESCAPE)).IsFalse();
        await Assert.That(run.Stderr.Trim()).Matches(@"^ls: 0 sessions, 0 need you, \d+ms$");
    }

    [Test]
    public async Task Doctor_on_a_fake_home_finds_every_agent_dir()
    {
        using var home = FakeHome.Create();
        var run = await MusterProcess.RunAsync(["doctor", "--json"], agent: false, home.Environment);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        var lines = run.Lines.Select(line => JsonDocument.Parse(line).RootElement).ToArray();
        await Assert.That(lines.Count(l => l.GetProperty("event").GetString() == "step" && l.GetProperty("status").GetString() == "ok")).IsEqualTo(7);
        await Assert.That(lines[^1].GetProperty("ok").GetBoolean()).IsTrue();
    }

    [Test]
    public async Task Doctor_with_no_agent_dirs_fails_with_a_fix()
    {
        using var home = FakeHome.Create();
        var empty = new Dictionary<string, string> { ["HOME"] = home.Root, ["USERPROFILE"] = home.Root };
        foreach (var name in new[] { "MUSTER_CLAUDE_DIR", "MUSTER_CODEX_DIR", "MUSTER_ANTIGRAVITY_DIR", "MUSTER_OPENCODE_DIR", "MUSTER_CURSOR_DIR", "MUSTER_GROK_DIR" })
        {
            empty[name] = Path.Combine(home.Root, "missing", name);
        }
        var run = await MusterProcess.RunAsync(["doctor", "--plain"], agent: false, empty);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Stdout).Contains("FAILED sessions");
        await Assert.That(run.Stderr).Contains("fix: set MUSTER_CLAUDE_DIR");
    }

    [Test]
    public async Task Unknown_command_is_a_usage_error()
    {
        var run = await MusterProcess.RunAsync("frobnicate");

        await Assert.That(run.ExitCode).IsEqualTo(2);
    }

    [Test]
    public async Task Bad_port_is_a_usage_error_with_a_next_command()
    {
        var run = await MusterProcess.RunAsync("serve", "--port", "lots");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stdout).IsEmpty();
        await Assert.That(run.Stderr).Contains("  try: muster serve --port 4590");
    }

    [Test]
    public async Task Help_has_examples_and_the_exit_codes()
    {
        var run = await MusterProcess.RunAsync("--help");

        await Assert.That(run.Stdout).Contains("Examples:");
        await Assert.That(run.Stdout).Contains("muster ls --json");
        await Assert.That(run.Stdout).Contains("Exit codes: 0 ok, 1 failed, 2 usage");
        await Assert.That(run.Lines.Length).IsLessThan(40);
    }

    [Test]
    public async Task Help_for_a_command_has_flags_and_examples()
    {
        var run = await MusterProcess.RunAsync("help", "serve");
        var direct = await MusterProcess.RunAsync("serve", "--help");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Stdout).Contains("--port");
        await Assert.That(run.Stdout).Contains("Examples:");
        await Assert.That(run.Stdout).IsEqualTo(direct.Stdout);
    }

    [Test]
    public async Task Skill_prints_frontmatter_and_covers_every_command_in_help()
    {
        var skill = await MusterProcess.RunAsync("skill");
        var help = await MusterProcess.RunAsync("--help");

        await Assert.That(skill.ExitCode).IsEqualTo(0);
        await Assert.That(skill.Stdout).StartsWith("---");
        await Assert.That(skill.Stdout).Contains("name: muster");
        await Assert.That(skill.Stdout).Contains("description: Use when");

        // two-space indent plus a name is a command line, option lines start with a dash
        var commands = help.Stdout.Split('\n')
            .Select(line => System.Text.RegularExpressions.Regex.Match(line, @"^  ([a-z][a-z-]*)\s{2,}\S"))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToArray();
        await Assert.That(commands).Contains("ls");
        foreach (var command in commands)
        {
            await Assert.That(skill.Stdout).Contains($"muster {command}");
        }
    }
}
