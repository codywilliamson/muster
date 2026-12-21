namespace Muster.Sessions.Grok;

// reads grok build sessions under ~/.grok (or $GROK_HOME). read-only.
// grok never persists a pending permission or question, so there is no NeedsYou here
public sealed class GrokSessionSource : ISessionSource
{
    // a turn with no file write for this long is treated as a crash, not as work
    public static readonly TimeSpan WORKING_STALE_AFTER = TimeSpan.FromMinutes(10);

    readonly TimeSpan _activeWindow;
    readonly GrokSessionFinder _finder;
    readonly Dictionary<string, GrokSessionTracker> _trackers = [];

    public GrokSessionSource(string grokDirectory, TimeSpan activeWindow)
    {
        _activeWindow = activeWindow;
        _finder = new GrokSessionFinder(Path.Combine(grokDirectory, "sessions"), activeWindow);
    }

    public AgentKind Agent => AgentKind.Grok;

    public ScanResult Scan(DateTimeOffset now)
    {
        var cutoff = now - _activeWindow;
        // dirs already followed are re-checked even when the listing skipped them, so a session
        // whose dir time lags its updates file is not lost
        var candidates = new HashSet<string>(_finder.Find(now));
        candidates.UnionWith(_trackers.Keys);

        var live = new List<(GrokSessionState State, DateTimeOffset WrittenAt)>();
        var skipped = 0;
        foreach (var directory in candidates)
        {
            if (!_trackers.TryGetValue(directory, out var tracker))
            {
                tracker = new GrokSessionTracker(directory);
            }

            tracker.Refresh(now);
            var writtenAt = tracker.WrittenAt;
            if (tracker.Unreadable && writtenAt >= cutoff)
            {
                // a summary.json we can't read is a session we can't list. kept so an unchanged file isn't re-read every scan
                skipped++;
                _trackers[directory] = tracker;
                continue;
            }

            if (!tracker.IsSession || writtenAt < cutoff)
            {
                _trackers.Remove(directory);
                continue;
            }

            _trackers[directory] = tracker;
            // children never build a snapshot, so their line times are pruned here with everyone's
            PulseBuckets.Prune(tracker.State.LineSeconds, now);
            if (!IsUnusedHusk(tracker.State))
            {
                live.Add((tracker.State, writtenAt));
            }
        }

        return new ScanResult(Snapshots(live, now), skipped);
    }

    List<SessionSnapshot> Snapshots(List<(GrokSessionState State, DateTimeOffset WrittenAt)> live, DateTimeOffset now)
    {
        var parentOf = new Dictionary<string, string?>();
        foreach (var (state, _) in live)
        {
            parentOf[state.Id!] = state.IsSubagent ? state.ParentId : null;
        }

        var children = live
            .Where(s => s.State.IsSubagent)
            .GroupBy(s => ParentChain.Root(s.State.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(s => (GrokChild.Build(s.State, s.WrittenAt, now), s.WrittenAt))));

        return live
            .Where(s => !s.State.IsSubagent)
            .Select(s => Build(s.State, s.WrittenAt, now, children.GetValueOrDefault(s.State.Id!) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ToList();
    }

    internal static bool IsWorking(GrokSessionState state, DateTimeOffset writtenAt, DateTimeOffset now) =>
        state.TurnActive && now - writtenAt <= WORKING_STALE_AFTER;

    internal static string TitleOf(GrokSessionState state) => DisplayText.Title(state.Title ?? state.FirstUserText);

    // grok creates a summary when the tui opens; untitled with no messages means nothing ever happened
    static bool IsUnusedHusk(GrokSessionState state) =>
        state.MessageCount == 0 && state.Title is null && state.FirstUserText is null && state.ParentId is null && !state.TurnActive;

    static SessionSnapshot Build(GrokSessionState state, DateTimeOffset writtenAt, DateTimeOffset now, ChildList children)
    {
        var working = IsWorking(state, writtenAt, now);
        // a stale turn went quiet when the files last changed, and its last activity is no longer news
        var since = state.TurnActive && !working ? writtenAt : state.StateSince ?? state.StartedAt ?? writtenAt;
        var activity = state.TurnActive && !working ? null : state.Activity;
        return new SessionSnapshot(
            Id: state.Id!,
            Agent: AgentKind.Grok,
            Title: TitleOf(state),
            Cwd: state.Cwd,
            Project: ProjectName(state.Cwd),
            Branch: state.Branch,
            Model: state.Model,
            State: working ? SessionState.Working : SessionState.Idle,
            StateSince: since,
            StartedAt: state.StartedAt,
            LastActivityAt: writtenAt,
            Activity: activity,
            ContextTokens: state.ContextTokens,
            ContextWindow: state.ContextWindow,
            Subagents: children.Working,
            Pid: null,
            Entrypoint: state.SessionKind,
            Pulse: PulseBuckets.FromSeconds(state.LineSeconds, now),
            Children: children.Children)
        {
            Stale = state.TurnActive && !working,
            Trail = state.Trail.Steps,
        };
    }

    // cwd may be a windows or posix path whatever machine runs the code
    static string ProjectName(string cwd)
    {
        var trimmed = cwd.TrimEnd('/', '\\');
        return trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }
}
