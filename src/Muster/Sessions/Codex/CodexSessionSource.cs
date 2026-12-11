namespace Muster.Sessions.Codex;

// reads codex rollouts under ~/.codex. read-only
public sealed class CodexSessionSource : ISessionSource
{
    // a turn with no file write for this long is treated as a crash, not as work
    public static readonly TimeSpan WORKING_STALE_AFTER = TimeSpan.FromMinutes(10);

    readonly TimeSpan _activeWindow;
    readonly CodexRolloutFinder _finder;
    readonly CodexSessionIndex _index;
    readonly Dictionary<string, CodexRolloutTracker> _trackers = [];

    public CodexSessionSource(string codexDirectory, TimeSpan activeWindow)
    {
        _activeWindow = activeWindow;
        _finder = new CodexRolloutFinder(Path.Combine(codexDirectory, "sessions"), activeWindow);
        _index = new CodexSessionIndex(Path.Combine(codexDirectory, "session_index.jsonl"));
    }

    public AgentKind Agent => AgentKind.Codex;

    // for tests: what every followed rollout holds right now
    internal IEnumerable<CodexRolloutState> TrackedStates() => _trackers.Values.Select(t => t.State);

    public ScanResult Scan(DateTimeOffset now)
    {
        var live = new List<(CodexRolloutState State, DateTimeOffset WrittenAt)>();
        var seen = new HashSet<string>();
        var skipped = 0;
        var cutoff = now - _activeWindow;
        foreach (var file in _finder.Find(now))
        {
            var writtenAt = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
            if (writtenAt < cutoff)
            {
                continue;
            }

            seen.Add(file.FullName);
            if (!_trackers.TryGetValue(file.FullName, out var tracker))
            {
                _trackers[file.FullName] = tracker = new CodexRolloutTracker(file.FullName);
            }

            tracker.Refresh(file, now);
            if (tracker.Unreadable)
            {
                skipped++;
            }

            // children never build a snapshot, so their line times are pruned here with everyone's
            PulseBuckets.Prune(tracker.State.LineSeconds, now);
            if (tracker.State.Id is not null)
            {
                live.Add((tracker.State, writtenAt));
            }
        }

        foreach (var gone in _trackers.Keys.Where(path => !seen.Contains(path)).ToList())
        {
            _trackers.Remove(gone);
        }

        return new ScanResult(Snapshots(live, now), skipped);
    }

    List<SessionSnapshot> Snapshots(List<(CodexRolloutState State, DateTimeOffset WrittenAt)> live, DateTimeOffset now)
    {
        var parentOf = new Dictionary<string, string?>();
        foreach (var (state, _) in live)
        {
            parentOf[state.Id!] = state.ParentId;
        }

        var children = live
            .Where(s => s.State.ParentId is not null)
            .GroupBy(s => ParentChain.Root(s.State.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(s => (CodexChild.Build(s.State, s.WrittenAt, now), s.WrittenAt))));

        return live
            .Where(s => s.State.ParentId is null)
            .Select(s => Build(s.State, s.WrittenAt, now, children.GetValueOrDefault(s.State.Id!) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ToList();
    }

    internal static bool IsWorking(CodexRolloutState state, DateTimeOffset writtenAt, DateTimeOffset now) =>
        state.TurnActive && now - writtenAt <= WORKING_STALE_AFTER;

    SessionSnapshot Build(CodexRolloutState state, DateTimeOffset writtenAt, DateTimeOffset now, ChildList children)
    {
        var working = IsWorking(state, writtenAt, now);
        // a stale turn went quiet when the file last changed
        var since = state.TurnActive && !working ? writtenAt : state.StateSince ?? state.StartedAt ?? writtenAt;
        var activity = working || state.Activity is not null ? state.Activity : null;
        return new SessionSnapshot(
            Id: state.Id!,
            Agent: AgentKind.Codex,
            Title: CodexTitle.Pick(_index.NameOf(state.Id!), state.FirstUserText),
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
            Entrypoint: state.Originator,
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
