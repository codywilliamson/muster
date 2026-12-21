namespace Muster.Sessions;

// the shell command that reopens a session in its own cli, or null when the agent has none.
// the id ends up in a command a person pastes into a shell, so anything but a plain token gives null
public static class ResumeCommands
{
    public const int MAX_ID_LENGTH = 128;

    public static string? For(AgentKind agent, string id)
    {
        if (!IsSafeId(id))
        {
            return null;
        }

        return agent switch
        {
            AgentKind.Claude => $"claude --resume {id}",
            AgentKind.Codex => $"codex resume {id}",
            AgentKind.Opencode => $"opencode --session {id}",
            AgentKind.Grok => $"grok --resume {id}",
            // antigravity and the cursor ide have no command that reopens a chat by id
            _ => null,
        };
    }

    // ascii letters, digits, - and _ only, and never a leading - that a cli would read as a flag
    public static bool IsSafeId(string id) =>
        id.Length is > 0 and <= MAX_ID_LENGTH
        && char.IsAsciiLetterOrDigit(id[0])
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
