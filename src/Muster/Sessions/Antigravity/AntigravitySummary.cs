namespace Muster.Sessions.Antigravity;

// one parsed row of conversation_summaries. a missing column comes through as "" or null
sealed record AntigravitySummary(
    string Id,
    string Title,
    string Preview,
    string AgentName,
    string ParentId,
    string Status,
    string Source,
    bool Killed,
    int StepCount,
    DateTimeOffset LastModifiedAt,
    DateTimeOffset? LastUserInputAt,
    string Cwd);
