namespace Muster.Sessions;

public enum AgentKind
{
    Claude,
    Codex,
    Antigravity,
    Opencode,
    Cursor,
    Grok,
}

public enum SessionState
{
    // a turn is running
    Working,
    // blocked mid-turn on the human: a permission prompt or a question
    NeedsYou,
    // the turn ended, the next move is the human's. StateSince says how long ago
    Idle,
}

// one live agent session, as every surface (ls, api, dashboard) sees it
public sealed record SessionSnapshot(
    string Id,
    AgentKind Agent,
    string Title,
    string Cwd,
    string Project,
    string? Branch,
    string? Model,
    SessionState State,
    DateTimeOffset StateSince,
    DateTimeOffset? StartedAt,
    DateTimeOffset LastActivityAt,
    // short, single line, at most ACTIVITY_MAX_LENGTH chars: "Bash: dotnet test", "Edit: Program.cs"
    string? Activity,
    long? ContextTokens,
    long? ContextWindow,
    // how many children are working right now, also ones cut from Children by the cap
    int Subagents,
    int? Pid,
    string? Entrypoint,
    // transcript events per minute, oldest first, PULSE_MINUTES buckets ending at the scan time
    IReadOnlyList<int> Pulse,
    // subagents and child threads, active first then most recent, at most ChildList.MAX_CHILDREN
    IReadOnlyList<ChildSession> Children)
{
    public const int ACTIVITY_MAX_LENGTH = 80;
    public const int PULSE_MINUTES = 30;
}

public sealed record Roster(DateTimeOffset GeneratedAt, IReadOnlyList<SessionSnapshot> Sessions);
