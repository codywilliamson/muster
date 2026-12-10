namespace Muster.Sessions.Claude;

// whether a claude subagent is still running, from its meta file, its transcript's write time and the parent's open calls
public static class SubagentState
{
    // a subagent that hasn't written for this long is treated as gone, not as work
    public static readonly TimeSpan WORKING_STALE_AFTER = TimeSpan.FromMinutes(10);

    // callOpen: the parent's Agent call for it has no tool_result yet and the parent isn't idle
    public static SessionState Of(SubagentMeta meta, DateTimeOffset writtenAt, bool callOpen, DateTimeOffset now)
    {
        if (meta.Finished || meta.StoppedByUser)
        {
            return SessionState.Idle;
        }

        if (callOpen)
        {
            return SessionState.Working;
        }

        // a foreground subagent with no open call has returned. a background one only shows itself by writing
        return !meta.Foreground && now - writtenAt <= WORKING_STALE_AFTER ? SessionState.Working : SessionState.Idle;
    }
}
