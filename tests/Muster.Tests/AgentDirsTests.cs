using Muster.Sessions;

namespace Muster.Tests;

public class AgentDirsTests
{
    static Func<string, string?> Vars(params (string Name, string Value)[] vars) =>
        name => vars.FirstOrDefault(v => v.Name == name).Value;

    [Test]
    public async Task Defaults_live_under_home()
    {
        await Assert.That(AgentDirs.Claude(Vars(), "/h")).IsEqualTo(Path.Combine("/h", ".claude"));
        await Assert.That(AgentDirs.Codex(Vars(), "/h")).IsEqualTo(Path.Combine("/h", ".codex"));
    }

    [Test]
    public async Task Muster_override_beats_the_agents_own_variable()
    {
        var vars = Vars(("MUSTER_CLAUDE_DIR", "/m/claude"), ("CLAUDE_CONFIG_DIR", "/c"), ("MUSTER_CODEX_DIR", "/m/codex"), ("CODEX_HOME", "/x"));

        await Assert.That(AgentDirs.Claude(vars, "/h")).IsEqualTo("/m/claude");
        await Assert.That(AgentDirs.Codex(vars, "/h")).IsEqualTo("/m/codex");
    }

    [Test]
    public async Task The_agents_own_variable_beats_home()
    {
        var vars = Vars(("CLAUDE_CONFIG_DIR", "/c"), ("CODEX_HOME", "/x"));

        await Assert.That(AgentDirs.Claude(vars, "/h")).IsEqualTo("/c");
        await Assert.That(AgentDirs.Codex(vars, "/h")).IsEqualTo("/x");
    }

    [Test]
    public async Task Antigravity_and_opencode_have_overrides_and_defaults()
    {
        var vars = Vars(("MUSTER_ANTIGRAVITY_DIR", "/m/ag"), ("MUSTER_OPENCODE_DIR", "/m/oc"));

        await Assert.That(AgentDirs.Antigravity(vars, "/h")).IsEqualTo("/m/ag");
        await Assert.That(AgentDirs.Opencode(vars, "/h")).IsEqualTo("/m/oc");
        await Assert.That(AgentDirs.Antigravity(Vars(), "/h")).IsEqualTo(Path.Combine("/h", ".gemini", "antigravity"));
        await Assert.That(AgentDirs.Opencode(Vars(), "/h")).IsEqualTo(Path.Combine("/h", ".local", "share", "opencode"));
        await Assert.That(AgentDirs.Opencode(Vars(("XDG_DATA_HOME", "/xdg")), "/h")).IsEqualTo(Path.Combine("/xdg", "opencode"));
    }

    [Test]
    public async Task All_lists_every_agent_kind_once()
    {
        var kinds = AgentDirs.All(Vars(), "/h", "/a").Select(d => d.Agent).Distinct().ToArray();

        await Assert.That(kinds).IsEquivalentTo(Enum.GetValues<AgentKind>());
    }

    [Test]
    public async Task Cursor_has_two_dirs_with_their_own_overrides()
    {
        var appData = Path.Combine("/h", "AppData", "Roaming");

        await Assert.That(AgentDirs.Cursor(Vars(), "/h")).IsEqualTo(Path.Combine("/h", ".cursor"));
        await Assert.That(AgentDirs.Cursor(Vars(("MUSTER_CURSOR_DIR", "/m/c")), "/h")).IsEqualTo("/m/c");
        await Assert.That(AgentDirs.CursorApp(Vars(), appData)).IsEqualTo(Path.Combine(appData, "Cursor"));
        await Assert.That(AgentDirs.CursorApp(Vars(("MUSTER_CURSOR_APP_DIR", "/m/app")), appData)).IsEqualTo("/m/app");
    }

    [Test]
    public async Task Grok_has_an_override_and_a_default_under_home()
    {
        await Assert.That(AgentDirs.Grok(Vars(), "/h")).IsEqualTo(Path.Combine("/h", ".grok"));
        await Assert.That(AgentDirs.Grok(Vars(("MUSTER_GROK_DIR", "/m/g")), "/h")).IsEqualTo("/m/g");
    }

    [Test]
    public async Task Agent_overrides_skip_the_secondary_cursor_dir()
    {
        var names = AgentDirs.AgentOverrides(Vars(), "/h", "/a");

        await Assert.That(names).Contains("MUSTER_CURSOR_DIR");
        await Assert.That(names).Contains("MUSTER_GROK_DIR");
        await Assert.That(names).DoesNotContain("MUSTER_CURSOR_APP_DIR");
    }
}
