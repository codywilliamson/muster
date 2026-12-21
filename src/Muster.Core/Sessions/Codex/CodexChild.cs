namespace Muster.Sessions.Codex;

// a child thread (session_meta has parent_thread_id) as its parent lists it
static class CodexChild
{
    // codex's role for a plain spawned agent, which says nothing worth showing
    const string DEFAULT_ROLE = "default";

    public static ChildSession Build(CodexRolloutState state, DateTimeOffset writtenAt, DateTimeOffset now)
    {
        var working = CodexSessionSource.IsWorking(state, writtenAt, now);
        return new ChildSession(
            Id: state.Id!,
            Title: Title(state),
            State: working ? SessionState.Working : SessionState.Idle,
            Activity: working ? state.Activity : null,
            StartedAt: state.StartedAt);
    }

    // "Ada (explorer)", "Ada", else the first prompt
    static string Title(CodexRolloutState state)
    {
        if (string.IsNullOrWhiteSpace(state.AgentNickname))
        {
            return DisplayText.Title(state.FirstUserText);
        }

        var role = state.AgentRole;
        return DisplayText.Title(string.IsNullOrWhiteSpace(role) || role == DEFAULT_ROLE
            ? state.AgentNickname
            : $"{state.AgentNickname} ({role})");
    }
}
