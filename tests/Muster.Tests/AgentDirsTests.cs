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
        var kinds = AgentDirs.All(Vars(), "/h").Select(d => d.Agent).ToArray();

        await Assert.That(kinds).IsEquivalentTo(Enum.GetValues<AgentKind>());
    }
}
