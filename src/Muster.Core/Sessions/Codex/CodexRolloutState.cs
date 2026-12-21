namespace Muster.Sessions.Codex;

// everything learned about one rollout file so far. mutated only by CodexLineReader
sealed class CodexRolloutState
{
    public string? Id { get; set; }
    public string? ParentId { get; set; }
    // set on child threads: the name codex gave the spawned agent and its role
    public string? AgentNickname { get; set; }
    public string? AgentRole { get; set; }
    public string Cwd { get; set; } = "";
    public string? Branch { get; set; }
    public string? Originator { get; set; }
    public DateTimeOffset? StartedAt { get; set; }

    public string? Model { get; set; }
    public long? ContextTokens { get; set; }
    public long? ContextWindow { get; set; }

    public bool TurnActive { get; set; }
    public DateTimeOffset? StateSince { get; set; }
    public string? Activity { get; set; }
    public string? FirstUserText { get; set; }
    // every activity set so far, newest last. it outlives the turn, unlike Activity
    public ActivityTrail Trail { get; } = new();

    // unix seconds of every line seen, pruned to the pulse window when a snapshot is built
    public Queue<long> LineSeconds { get; } = new();
}
