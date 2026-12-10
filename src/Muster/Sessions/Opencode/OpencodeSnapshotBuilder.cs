namespace Muster.Sessions.Opencode;

// maps cached session data to snapshots at a given time
static class OpencodeSnapshotBuilder
{
    // a turn with no write for this long is treated as a crash, not as work
    public static readonly TimeSpan WORKING_STALE_AFTER = TimeSpan.FromMinutes(10);
    // a question waits on a human who may be away, so it outlives the working cutoff
    public static readonly TimeSpan QUESTION_STALE_AFTER = TimeSpan.FromHours(2);

    public static List<SessionSnapshot> Build(IReadOnlyList<OpencodeSessionData> sessions, DateTimeOffset now, TimeSpan window)
    {
        var cutoffMs = (now - window).ToUnixTimeMilliseconds();
        var live = sessions.Where(s => s.Row.UpdatedMs >= cutoffMs).ToList();
        var workingChildren = live
            .Where(s => s.Row.ParentId is not null && IsWorking(s.Turn, now))
            .GroupBy(s => s.Row.ParentId!)
            .ToDictionary(g => g.Key, g => g.Count());

        return live
            .Where(s => s.Row.ParentId is null)
            .Select(s => Build(s, now, workingChildren.GetValueOrDefault(s.Row.Id)))
            .OrderByDescending(s => s.LastActivityAt)
            .ToList();
    }

    static bool IsWorking(OpencodeTurn turn, DateTimeOffset now) =>
        turn.InProgress && now - FromMs(turn.TouchedMs) <= WORKING_STALE_AFTER;

    static bool IsAsking(OpencodeTurn turn, DateTimeOffset now) =>
        turn.InProgress && turn.AsksQuestion && now - FromMs(turn.TouchedMs) <= QUESTION_STALE_AFTER;

    static SessionSnapshot Build(OpencodeSessionData data, DateTimeOffset now, int subagents)
    {
        var turn = data.Turn;
        var row = data.Row;
        var state = IsAsking(turn, now) ? SessionState.NeedsYou : IsWorking(turn, now) ? SessionState.Working : SessionState.Idle;
        var touched = FromMs(turn.TouchedMs);
        var since = state == SessionState.Idle
            ? FromMs(turn.InProgress ? turn.TouchedMs : turn.CompletedMs ?? turn.TouchedMs)
            : FromMs(turn.StartedMs ?? turn.TouchedMs);
        var project = ProjectName(row.Directory);
        return new SessionSnapshot(
            Id: row.Id,
            Agent: AgentKind.Opencode,
            Title: DisplayText.Title(string.IsNullOrWhiteSpace(row.Title) ? project : row.Title),
            Cwd: row.Directory,
            Project: project,
            Branch: data.Branch,
            Model: turn.Model,
            State: state,
            StateSince: since,
            StartedAt: FromMs(row.CreatedMs),
            LastActivityAt: touched,
            Activity: turn.Activity,
            ContextTokens: turn.ContextTokens,
            ContextWindow: null,
            Subagents: subagents,
            Pid: null,
            Entrypoint: null,
            Pulse: OpencodePulse.Build(data.PartMs, now));
    }

    static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);

    // the directory may be a windows or posix path whatever machine runs the code
    static string ProjectName(string directory)
    {
        var trimmed = directory.TrimEnd('/', '\\');
        return trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }
}
