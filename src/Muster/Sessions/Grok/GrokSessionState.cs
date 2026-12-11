namespace Muster.Sessions.Grok;

// everything learned about one session dir so far. summary fields come from GrokSummaryReader,
// tokens from GrokSignalsReader, the live turn from GrokUpdateReader
sealed class GrokSessionState
{
    public string? Id { get; set; }
    public string Cwd { get; set; } = "";
    public string? ParentId { get; set; }
    // "subagent", "subagent_fork", "fork", "worktree", "headless" or null for a plain session
    public string? SessionKind { get; set; }
    public string? Branch { get; set; }
    public string? Model { get; set; }
    public string? Title { get; set; }
    public long MessageCount { get; set; }
    public DateTimeOffset? StartedAt { get; set; }

    public long? ContextTokens { get; set; }
    public long? ContextWindow { get; set; }

    public bool TurnActive { get; set; }
    public DateTimeOffset? StateSince { get; set; }
    public string? Activity { get; set; }
    public string? FirstUserText { get; set; }
    // tool calls and turn results so far, newest last. it outlives the turn, unlike Activity
    public ActivityTrail Trail { get; } = new();

    // unix seconds of every update line seen, pruned to the pulse window each scan
    public Queue<long> LineSeconds { get; } = new();

    public bool IsSubagent => ParentId is not null && SessionKind?.StartsWith(GrokSummaryReader.SUBAGENT_KIND_PREFIX, StringComparison.Ordinal) == true;
}
