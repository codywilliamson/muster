using Muster.Sessions;

namespace Muster.Shared.Output;

public static class StateNames
{
    // the same spelling as the json wire, so plain lines and json agree
    public static string Wire(SessionState state) => state switch
    {
        SessionState.NeedsYou => "needs_you",
        SessionState.Working => "working",
        _ => "idle",
    };

    public static string Wire(AgentKind agent) => agent switch
    {
        AgentKind.Codex => "codex",
        AgentKind.Antigravity => "antigravity",
        AgentKind.Opencode => "opencode",
        AgentKind.Cursor => "cursor",
        AgentKind.Grok => "grok",
        _ => "claude",
    };

    public static string Wire(SourceHealth health) => health switch
    {
        SourceHealth.Failing => "failing",
        SourceHealth.Degraded => "degraded",
        SourceHealth.Absent => "absent",
        _ => "ok",
    };

    public static string Human(SessionState state) => state switch
    {
        SessionState.NeedsYou => "needs you",
        SessionState.Working => "working",
        _ => "idle",
    };
}
