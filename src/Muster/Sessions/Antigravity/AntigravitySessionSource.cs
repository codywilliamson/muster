namespace Muster.Sessions.Antigravity;

// reads google antigravity conversations from ~/.gemini/antigravity/conversation_summaries.db. read-only.
// the app and the agy cli both write there (the cli also mirrors into ~/.gemini/antigravity-cli)
public sealed class AntigravitySessionSource : ISessionSource
{
    // a busy status with no write for this long is treated as a crash, not as work
    public static readonly TimeSpan WORKING_STALE_AFTER = TimeSpan.FromMinutes(10);
    // with no recognised status, only a write this recent counts as work
    public static readonly TimeSpan UNKNOWN_STATUS_WORKING_WINDOW = TimeSpan.FromSeconds(30);
    // used as the project name when the conversation has no workspace folder
    public const string NO_WORKSPACE_PROJECT = "antigravity";
    const string SUMMARY_DB = "conversation_summaries.db";
    const string SOURCE_PREFIX = "CORTEX_TRAJECTORY_SOURCE_";

    readonly TimeSpan _activeWindow;
    readonly AntigravitySummaryDb _db;
    readonly Dictionary<string, AntigravityStepPulse> _pulses = [];

    // the app (Antigravity.exe, Antigravity.app, antigravity on linux) and the agy cli. the app's language_server is
    // left out: it only runs under the app, and windsurf ships a server with the same name
    public static readonly string[] OWNER_PROCESS_NAMES = ["Antigravity", "agy"];

    // ownerRunning says whether antigravity is up (see ReadOnlySqlite). production passes OwnerProcess.Named(OWNER_PROCESS_NAMES)
    public AntigravitySessionSource(string antigravityDirectory, TimeSpan activeWindow, Func<bool> ownerRunning)
    {
        _activeWindow = activeWindow;
        _db = new AntigravitySummaryDb(Path.Combine(antigravityDirectory, SUMMARY_DB), ownerRunning);
    }

    public AgentKind Agent => AgentKind.Antigravity;

    public ScanResult Scan(DateTimeOffset now)
    {
        var cutoff = now - _activeWindow;
        var read = _db.Read();
        var live = read.Rows.Where(r => r.LastModifiedAt >= cutoff).ToList();
        TrackPulses(live);

        var parentOf = new Dictionary<string, string?>();
        foreach (var row in live)
        {
            parentOf[row.Id] = row.ParentId.Length > 0 ? row.ParentId : null;
        }

        // subagent conversations are listed under the top of their parent chain
        var children = live
            .Where(r => r.ParentId.Length > 0)
            .GroupBy(r => ParentChain.Root(r.ParentId, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(r => (Child(r, now), r.LastModifiedAt))));

        var sessions = live
            .Where(r => r.ParentId.Length == 0)
            .Select(r => Build(r, now, children.GetValueOrDefault(r.Id) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ToList();
        return new ScanResult(sessions, read.Skipped);
    }

    // the summary db has no tool calls or start time, so a child is a name and a state
    static ChildSession Child(AntigravitySummary row, DateTimeOffset now) => new(
        Id: row.Id,
        Title: AntigravityTitle.ForChild(row.AgentName, row.Title, row.Preview),
        State: IsWorking(row, now) ? SessionState.Working : SessionState.Idle,
        Activity: null,
        StartedAt: null);

    void TrackPulses(List<AntigravitySummary> live)
    {
        var ids = live.Select(r => r.Id).ToHashSet();
        foreach (var gone in _pulses.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _pulses.Remove(gone);
        }

        foreach (var row in live)
        {
            if (!_pulses.TryGetValue(row.Id, out var pulse))
            {
                _pulses[row.Id] = pulse = new AntigravityStepPulse();
            }

            pulse.Observe(row.StepCount, row.LastModifiedAt);
        }
    }

    // busy by the agent's own status but quiet past the cutoff
    static bool IsStale(AntigravitySummary row, DateTimeOffset now) =>
        !row.Killed && AntigravityRunStatusParser.Parse(row.Status) == AntigravityRunStatus.Busy && now - row.LastModifiedAt > WORKING_STALE_AFTER;

    static bool IsWorking(AntigravitySummary row, DateTimeOffset now)
    {
        if (row.Killed)
        {
            return false;
        }

        var quiet = now - row.LastModifiedAt;
        return AntigravityRunStatusParser.Parse(row.Status) switch
        {
            AntigravityRunStatus.Busy => quiet <= WORKING_STALE_AFTER,
            AntigravityRunStatus.Unknown => quiet <= UNKNOWN_STATUS_WORKING_WINDOW,
            _ => false,
        };
    }

    SessionSnapshot Build(AntigravitySummary row, DateTimeOffset now, ChildList children)
    {
        var working = IsWorking(row, now);
        // a working turn started at the last prompt; anything else went quiet at the last write
        var since = working && row.LastUserInputAt is { } input && input <= row.LastModifiedAt ? input : row.LastModifiedAt;
        return new SessionSnapshot(
            Id: row.Id,
            Agent: AgentKind.Antigravity,
            Title: AntigravityTitle.Pick(row.Title, row.Preview, row.AgentName),
            Cwd: row.Cwd,
            Project: ProjectName(row.Cwd),
            Branch: null,
            Model: null,
            State: working ? SessionState.Working : SessionState.Idle,
            StateSince: since,
            StartedAt: null,
            LastActivityAt: row.LastModifiedAt,
            Activity: null,
            ContextTokens: null,
            ContextWindow: null,
            Subagents: children.Working,
            Pid: null,
            Entrypoint: Entrypoint(row.Source),
            Pulse: _pulses[row.Id].Build(now),
            Children: children.Children)
        {
            Stale = IsStale(row, now),
        };
    }

    // cwd may be a windows or posix path whatever machine runs the code
    static string ProjectName(string cwd)
    {
        var trimmed = cwd.TrimEnd('/', '\\');
        var leaf = trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
        return leaf.Length > 0 ? leaf : NO_WORKSPACE_PROJECT;
    }

    // CORTEX_TRAJECTORY_SOURCE_CLI -> "cli". the app leaves the column empty, which stays null
    static string? Entrypoint(string source) =>
        source.StartsWith(SOURCE_PREFIX, StringComparison.Ordinal) && source.Length > SOURCE_PREFIX.Length
            ? source[SOURCE_PREFIX.Length..].ToLowerInvariant()
            : null;
}
