namespace Muster.Sessions.Claude;

// live Claude Code sessions. the registry in sessions/ says which are running and whether they are busy;
// the transcript in projects/ says what they are doing. read-only: nothing is ever written under the directory
public sealed class ClaudeSessionSource : ISessionSource
{
    const string SESSIONS_FOLDER = "sessions";
    const string PROJECTS_FOLDER = "projects";
    const string STATUS_BUSY = "busy";
    // a background shell command is running
    const string STATUS_SHELL = "shell";
    // blocked on a permission prompt, a question or a dialog (the registry also carries waitingFor text)
    const string STATUS_WAITING = "waiting";

    readonly RegistryReader _registry;
    readonly string _projectsDirectory;
    // (pid, registry startedAt) -> still the process that wrote the entry
    readonly Func<int, DateTimeOffset?, bool> _isProcessAlive;
    readonly Dictionary<string, TranscriptFollower> _followers = new(StringComparer.Ordinal);
    readonly Dictionary<string, SubagentFolder> _subagents = new(StringComparer.Ordinal);
    static readonly IReadOnlyDictionary<string, string?> NoOpenCalls = new Dictionary<string, string?>();

    // activeWindow is accepted for the caller's wiring; only registry-live sessions are listed so it has no job here
    public ClaudeSessionSource(string claudeDirectory, Func<int, DateTimeOffset?, bool> isProcessAlive, TimeSpan activeWindow)
    {
        _ = activeWindow;
        _registry = new RegistryReader(Path.Combine(claudeDirectory, SESSIONS_FOLDER));
        _projectsDirectory = Path.Combine(claudeDirectory, PROJECTS_FOLDER);
        _isProcessAlive = isProcessAlive;
    }

    public AgentKind Agent => AgentKind.Claude;

    public ScanResult Scan(DateTimeOffset now)
    {
        var snapshots = new List<SessionSnapshot>();
        var live = new HashSet<string>(StringComparer.Ordinal);
        var entries = _registry.Read(now);
        var skipped = _registry.Skipped;
        foreach (var entry in entries)
        {
            if (live.Contains(entry.SessionId))
            {
                continue;
            }

            try
            {
                if (!_isProcessAlive(entry.Pid, entry.StartedAt))
                {
                    continue;
                }

                snapshots.Add(Build(entry, now));
                live.Add(entry.SessionId);
            }
            catch (Exception)
            {
                // one broken session never takes the others down, but it is missing, so it is counted
                skipped++;
            }
        }

        foreach (var gone in _followers.Keys.Where(id => !live.Contains(id)).ToList())
        {
            _followers.Remove(gone);
            _subagents.Remove(gone);
        }

        snapshots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return new ScanResult(snapshots, skipped);
    }

    SessionSnapshot Build(RegistryEntry entry, DateTimeOffset now)
    {
        if (!_followers.TryGetValue(entry.SessionId, out var follower))
        {
            follower = new TranscriptFollower(_projectsDirectory, entry.SessionId);
            _followers[entry.SessionId] = follower;
        }

        follower.Refresh(entry.Cwd, now);
        var transcript = follower.State;
        var state = MapState(entry.Status);
        var stateSince = entry.StatusUpdatedAt ?? entry.UpdatedAt ?? entry.StartedAt ?? now;
        var lastActivity = Latest(entry.UpdatedAt, transcript.LastLineAt) ?? stateSince;
        var title = DisplayText.Title(entry.Name ?? transcript.CustomTitle ?? transcript.LastPrompt);
        if (!_subagents.TryGetValue(entry.SessionId, out var subagents))
        {
            _subagents[entry.SessionId] = subagents = new SubagentFolder();
        }

        // an idle parent has no turn running, so its unanswered calls aren't running either
        var children = subagents.Scan(follower.TranscriptPath, state == SessionState.Idle ? NoOpenCalls : transcript.PendingSubagents, now);

        return new SessionSnapshot(
            entry.SessionId,
            AgentKind.Claude,
            title,
            entry.Cwd,
            LeafFolder(entry.Cwd),
            transcript.Branch,
            transcript.Model,
            state,
            stateSince,
            entry.StartedAt,
            lastActivity,
            transcript.ActivityFor(state),
            transcript.ContextTokens,
            null,
            children.Working,
            entry.Pid,
            entry.Entrypoint,
            transcript.Pulse(now),
            children.Children)
        {
            Trail = transcript.Trail,
        };
    }

    // an unknown or missing status counts as idle: never claim work or a need we cannot see
    static SessionState MapState(string? status) => status switch
    {
        STATUS_BUSY or STATUS_SHELL => SessionState.Working,
        STATUS_WAITING => SessionState.NeedsYou,
        _ => SessionState.Idle,
    };

    static DateTimeOffset? Latest(DateTimeOffset? a, DateTimeOffset? b) =>
        a is null ? b : b is null ? a : a > b ? a : b;

    static string LeafFolder(string cwd)
    {
        var trimmed = cwd.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }
}
