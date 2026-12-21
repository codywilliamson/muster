namespace Muster.Sessions.Grok;

// a subagent session (session_kind subagent*, parent_session_id set) as its parent lists it
static class GrokChild
{
    public static ChildSession Build(GrokSessionState state, DateTimeOffset writtenAt, DateTimeOffset now)
    {
        var working = GrokSessionSource.IsWorking(state, writtenAt, now);
        return new ChildSession(
            Id: state.Id!,
            Title: GrokSessionSource.TitleOf(state),
            State: working ? SessionState.Working : SessionState.Idle,
            Activity: working ? state.Activity : null,
            StartedAt: state.StartedAt);
    }
}
