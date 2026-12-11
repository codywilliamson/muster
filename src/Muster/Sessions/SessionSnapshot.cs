using System.Text.Json.Serialization;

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
    // transcript events per minute, oldest first, PULSE_MINUTES buckets ending at the scan time.
    // pulse and children are ordered last on the wire so resume_command lands right after entrypoint
    [property: JsonPropertyOrder(SessionSnapshot.WIRE_ORDER_LAST)] IReadOnlyList<int> Pulse,
    // subagents and child threads, active first then most recent, at most ChildList.MAX_CHILDREN
    [property: JsonPropertyOrder(SessionSnapshot.WIRE_ORDER_LAST)] IReadOnlyList<ChildSession> Children)
{
    public const int ACTIVITY_MAX_LENGTH = 80;
    public const int PULSE_MINUTES = 30;
    public const int WIRE_ORDER_LAST = 1;

    // the last things the session did, oldest first, at most ActivityTrail.MAX_STEPS. empty when the agent's files don't say
    [JsonPropertyOrder(WIRE_ORDER_LAST)]
    public IReadOnlyList<TrailStep> Trail { get; init; } = [];

    // worked out from agent and id in one place, so no source has to know it
    public string? ResumeCommand => ResumeCommands.For(Agent, Id);

    // the agent's own data says the turn is still active, but it has been quiet past WORKING_STALE_AFTER, so State is Idle.
    // not a finish: a wait for done must not count it. only sources that parse their own turn signal set it
    public bool Stale { get; init; }
}

// sources has one entry per agent muster reads, in AgentKind order
public sealed record Roster(DateTimeOffset GeneratedAt, IReadOnlyList<SourceStatus> Sources, IReadOnlyList<SessionSnapshot> Sessions);
