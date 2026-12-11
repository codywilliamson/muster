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
        var parentOf = new Dictionary<string, string?>();
        foreach (var s in live)
        {
            parentOf[s.Row.Id] = s.Row.ParentId;
        }

        var children = live
            .Where(s => s.Row.ParentId is not null)
            .GroupBy(s => ParentChain.Root(s.Row.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(s => (Child(s, now), FromMs(s.Turn.TouchedMs)))));

        return live
            .Where(s => s.Row.ParentId is null)
            .Select(s => Build(s, now, children.GetValueOrDefault(s.Row.Id) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ToList();
    }

    static bool IsWorking(OpencodeTurn turn, DateTimeOffset now) =>
        turn.InProgress && now - FromMs(turn.TouchedMs) <= WORKING_STALE_AFTER;

    static bool IsAsking(OpencodeTurn turn, DateTimeOffset now) =>
        turn.InProgress && turn.AsksQuestion && now - FromMs(turn.TouchedMs) <= QUESTION_STALE_AFTER;

    static SessionState StateOf(OpencodeTurn turn, DateTimeOffset now) =>
        IsAsking(turn, now) ? SessionState.NeedsYou : IsWorking(turn, now) ? SessionState.Working : SessionState.Idle;

    // a child session (parent_id set), titled by its own session title
    static ChildSession Child(OpencodeSessionData data, DateTimeOffset now)
    {
        var state = StateOf(data.Turn, now);
        return new ChildSession(
            Id: data.Row.Id,
            Title: DisplayText.Title(data.Row.Title),
            State: state,
            Activity: state == SessionState.Idle ? null : data.Turn.Activity,
            StartedAt: FromMs(data.Row.CreatedMs));
    }

    static SessionSnapshot Build(OpencodeSessionData data, DateTimeOffset now, ChildList children)
    {
        var turn = data.Turn;
        var row = data.Row;
        var state = StateOf(turn, now);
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
            Subagents: children.Working,
            Pid: null,
            Entrypoint: null,
            Pulse: OpencodePulse.Build(data.PartMs, now),
            Children: children.Children)
        {
            // still in progress by opencode's own data but not working, and not waiting on a question
            Stale = turn.InProgress && state == SessionState.Idle,
            Trail = data.Trail,
        };
    }

    static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);

    // the directory may be a windows or posix path whatever machine runs the code
    static string ProjectName(string directory)
    {
        var trimmed = directory.TrimEnd('/', '\\');
        return trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }
}
