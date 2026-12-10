using Muster.Sessions.Antigravity;
using Muster.Sessions.Claude;
using Muster.Sessions.Codex;
using Muster.Sessions.Cursor;
using Muster.Sessions.Grok;
using Muster.Sessions.Opencode;

namespace Muster.Sessions;

// the one place that knows which agents muster reads
public static class SessionSources
{
    // agents without a live-process registry count as active when touched this recently
    static readonly TimeSpan ACTIVE_WINDOW = TimeSpan.FromHours(12);

    public static IReadOnlyList<ISessionSource> ForMachine(Func<string, string?> getVariable, string homeDirectory, string appDataDirectory) =>
    [
        new ClaudeSessionSource(AgentDirs.Claude(getVariable, homeDirectory), ProcessProbe.IsAlive, ACTIVE_WINDOW),
        new CodexSessionSource(AgentDirs.Codex(getVariable, homeDirectory), ACTIVE_WINDOW),
        new AntigravitySessionSource(
            AgentDirs.Antigravity(getVariable, homeDirectory), ACTIVE_WINDOW, OwnerProcess.Named(AntigravitySessionSource.OWNER_PROCESS_NAMES)),
        new OpencodeSessionSource(
            AgentDirs.Opencode(getVariable, homeDirectory), ACTIVE_WINDOW, OwnerProcess.Named(OpencodeSessionSource.OWNER_PROCESS_NAMES)),
        new CursorSessionSource(
            AgentDirs.CursorApp(getVariable, appDataDirectory), ACTIVE_WINDOW, OwnerProcess.Named(CursorSessionSource.OWNER_PROCESS_NAMES)),
        new GrokSessionSource(AgentDirs.Grok(getVariable, homeDirectory), ACTIVE_WINDOW),
    ];
}
