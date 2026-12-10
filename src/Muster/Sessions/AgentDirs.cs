namespace Muster.Sessions;

public sealed record AgentDir(AgentKind Agent, string Path, string OverrideVariable);

// where each agent keeps its files. MUSTER_* wins so tests and odd setups can point anywhere,
// then the agent's own override if it has one, then the default under home
public static class AgentDirs
{
    public const string CLAUDE_OVERRIDE = "MUSTER_CLAUDE_DIR";
    public const string CODEX_OVERRIDE = "MUSTER_CODEX_DIR";
    public const string ANTIGRAVITY_OVERRIDE = "MUSTER_ANTIGRAVITY_DIR";
    public const string OPENCODE_OVERRIDE = "MUSTER_OPENCODE_DIR";
    const string CLAUDE_CONFIG_DIR = "CLAUDE_CONFIG_DIR";
    const string CODEX_HOME = "CODEX_HOME";
    const string XDG_DATA_HOME = "XDG_DATA_HOME";
    const string OPENCODE_NAME = "opencode";

    public static string Claude(Func<string, string?> getVariable, string homeDirectory) =>
        FirstSet(getVariable, CLAUDE_OVERRIDE, CLAUDE_CONFIG_DIR) ?? Path.Combine(homeDirectory, ".claude");

    public static string Codex(Func<string, string?> getVariable, string homeDirectory) =>
        FirstSet(getVariable, CODEX_OVERRIDE, CODEX_HOME) ?? Path.Combine(homeDirectory, ".codex");

    public static string Antigravity(Func<string, string?> getVariable, string homeDirectory) =>
        FirstSet(getVariable, ANTIGRAVITY_OVERRIDE) ?? Path.Combine(homeDirectory, ".gemini", "antigravity");

    // opencode follows xdg on every os, windows included
    public static string Opencode(Func<string, string?> getVariable, string homeDirectory) =>
        FirstSet(getVariable, OPENCODE_OVERRIDE)
        ?? (FirstSet(getVariable, XDG_DATA_HOME) is { } data ? Path.Combine(data, OPENCODE_NAME) : null)
        ?? Path.Combine(homeDirectory, ".local", "share", OPENCODE_NAME);

    public static IReadOnlyList<AgentDir> All(Func<string, string?> getVariable, string homeDirectory) =>
    [
        new(AgentKind.Claude, Claude(getVariable, homeDirectory), CLAUDE_OVERRIDE),
        new(AgentKind.Codex, Codex(getVariable, homeDirectory), CODEX_OVERRIDE),
        new(AgentKind.Antigravity, Antigravity(getVariable, homeDirectory), ANTIGRAVITY_OVERRIDE),
        new(AgentKind.Opencode, Opencode(getVariable, homeDirectory), OPENCODE_OVERRIDE),
    ];

    static string? FirstSet(Func<string, string?> getVariable, params string[] names)
    {
        foreach (var name in names)
        {
            if (getVariable(name) is { Length: > 0 } value)
            {
                return value;
            }
        }
        return null;
    }
}
