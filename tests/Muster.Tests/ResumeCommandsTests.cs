using Muster.Sessions;

namespace Muster.Tests;

public class ResumeCommandsTests
{
    const string ID = "0b1c2d3e-0000-4000-8000-000000000001";

    [Test]
    [Arguments(AgentKind.Claude, "claude --resume " + ID)]
    [Arguments(AgentKind.Codex, "codex resume " + ID)]
    [Arguments(AgentKind.Opencode, "opencode --session " + ID)]
    [Arguments(AgentKind.Grok, "grok --resume " + ID)]
    public async Task Agents_with_a_resume_command_get_it_with_the_id(AgentKind agent, string expected)
    {
        await Assert.That(ResumeCommands.For(agent, ID)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(AgentKind.Antigravity)]
    [Arguments(AgentKind.Cursor)]
    public async Task Agents_without_one_get_null(AgentKind agent)
    {
        await Assert.That(ResumeCommands.For(agent, ID)).IsNull();
    }

    [Test]
    [Arguments("")]
    [Arguments("a b")]
    [Arguments("a;rm")]
    [Arguments("$(id)")]
    [Arguments("a`b`")]
    [Arguments("a|b")]
    [Arguments("a&b")]
    [Arguments("a'b")]
    [Arguments("a\"b")]
    [Arguments("a/b")]
    [Arguments("a\\b")]
    [Arguments("a.b")]
    [Arguments("a\nb")]
    [Arguments("--dangerous-flag")]
    [Arguments("_leading")]
    [Arguments("sessié")]
    public async Task An_id_that_is_not_a_plain_token_gives_null(string id)
    {
        await Assert.That(ResumeCommands.For(AgentKind.Claude, id)).IsNull();
    }

    [Test]
    public async Task An_id_past_the_length_limit_gives_null()
    {
        await Assert.That(ResumeCommands.For(AgentKind.Claude, new string('a', ResumeCommands.MAX_ID_LENGTH))).IsNotNull();
        await Assert.That(ResumeCommands.For(AgentKind.Claude, new string('a', ResumeCommands.MAX_ID_LENGTH + 1))).IsNull();
    }

    [Test]
    [Arguments("ses_3f2a9b")]
    [Arguments("oc-ses_3f2a9b")]
    [Arguments("ABC-123_x")]
    public async Task Letters_digits_dashes_and_underscores_pass(string id)
    {
        await Assert.That(ResumeCommands.For(AgentKind.Opencode, id)).IsEqualTo("opencode --session " + id);
    }

    [Test]
    public async Task A_snapshot_carries_the_command_for_its_agent_and_id()
    {
        await Assert.That(Sessions.Make("abc", agent: AgentKind.Codex).ResumeCommand).IsEqualTo("codex resume abc");
        await Assert.That(Sessions.Make("a b").ResumeCommand).IsNull();
    }
}
