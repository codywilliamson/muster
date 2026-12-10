namespace Muster.Sessions;

// Label is set when one agent has more than one dir, so doctor can tell them apart
public sealed record AgentDir(AgentKind Agent, string Path, string OverrideVariable, string? Label = null);

// where each agent keeps its files. MUSTER_* wins so tests and odd setups can point anywhere,
// then the agent's own override if it has one, then the default under home
public static class AgentDirs
{
    public const string CLAUDE_OVERRIDE = "MUSTER_CLAUDE_DIR";
    public const string CODEX_OVERRIDE = "MUSTER_CODEX_DIR";
    public const string ANTIGRAVITY_OVERRIDE = "MUSTER_ANTIGRAVITY_DIR";
    public const string OPENCODE_OVERRIDE = "MUSTER_OPENCODE_DIR";
    public const string CURSOR_OVERRIDE = "MUSTER_CURSOR_DIR";
    public const string CURSOR_APP_OVERRIDE = "MUSTER_CURSOR_APP_DIR";
    public const string GROK_OVERRIDE = "MUSTER_GROK_DIR";
    const string CLAUDE_CONFIG_DIR = "CLAUDE_CONFIG_DIR";
    const string CODEX_HOME = "CODEX_HOME";
    const string GROK_HOME = "GROK_HOME";
    const string XDG_DATA_HOME = "XDG_DATA_HOME";
    const string OPENCODE_NAME = "opencode";
    const string CURSOR_APP_NAME = "Cursor";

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

    public static string Cursor(Func<string, string?> getVariable, string homeDirectory) =>
        FirstSet(getVariable, CURSOR_OVERRIDE) ?? Path.Combine(homeDirectory, ".cursor");

    // appDataDirectory is the os per-user app data root, passed in from CliEnvironment:
    // %APPDATA% on windows, ~/Library/Application Support on macos, $XDG_CONFIG_HOME or ~/.config on linux
    public static string CursorApp(Func<string, string?> getVariable, string appDataDirectory) =>
        FirstSet(getVariable, CURSOR_APP_OVERRIDE) ?? Path.Combine(appDataDirectory, CURSOR_APP_NAME);

    // grok build reads GROK_HOME itself, and uses ~/.grok on every os
    public static string Grok(Func<string, string?> getVariable, string homeDirectory) =>
        FirstSet(getVariable, GROK_OVERRIDE, GROK_HOME) ?? Path.Combine(homeDirectory, ".grok");

    // the override variables worth naming in a "no agent dir found" hint
    public static IReadOnlyList<string> AgentOverrides(Func<string, string?> getVariable, string homeDirectory, string appDataDirectory) =>
        [.. All(getVariable, homeDirectory, appDataDirectory).Where(d => d.Label is null).Select(d => d.OverrideVariable)];

    public static IReadOnlyList<AgentDir> All(Func<string, string?> getVariable, string homeDirectory, string appDataDirectory) =>
    [
        new(AgentKind.Claude, Claude(getVariable, homeDirectory), CLAUDE_OVERRIDE),
        new(AgentKind.Codex, Codex(getVariable, homeDirectory), CODEX_OVERRIDE),
        new(AgentKind.Antigravity, Antigravity(getVariable, homeDirectory), ANTIGRAVITY_OVERRIDE),
        new(AgentKind.Opencode, Opencode(getVariable, homeDirectory), OPENCODE_OVERRIDE),
        new(AgentKind.Cursor, Cursor(getVariable, homeDirectory), CURSOR_OVERRIDE),
        new(AgentKind.Cursor, CursorApp(getVariable, appDataDirectory), CURSOR_APP_OVERRIDE, "app"),
        new(AgentKind.Grok, Grok(getVariable, homeDirectory), GROK_OVERRIDE),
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
