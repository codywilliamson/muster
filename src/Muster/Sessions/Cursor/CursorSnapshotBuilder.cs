namespace Muster.Sessions.Cursor;

// maps cached composers to snapshots at a given time
sealed class CursorSnapshotBuilder(CursorWorkspaceFolders folders)
{
    // a generating composer with no write for this long is treated as a crash, not as work
    public static readonly TimeSpan WORKING_STALE_AFTER = TimeSpan.FromMinutes(10);
    // an approval waits on a human who may be away, so it outlives the working cutoff
    public static readonly TimeSpan APPROVAL_STALE_AFTER = TimeSpan.FromHours(2);
    public const string UNTITLED = "untitled";
    const string SUBAGENT_TITLE = "subagent";
    // everything here comes from cursor's ide store
    const string ENTRYPOINT = "ide";

    readonly Dictionary<string, CursorTrack> _tracks = [];

    // ids whose run marker is still set but whose chat has been quiet past WORKING_STALE_AFTER, as of the last Build.
    // they read idle; a follow-up can show them as stale
    public IReadOnlySet<string> RunMarkedActiveButQuiet { get; private set; } = new HashSet<string>();

    public List<SessionSnapshot> Build(IReadOnlyList<CursorComposer> composers, DateTimeOffset now, TimeSpan window)
    {
        var cutoffMs = (now - window).ToUnixTimeMilliseconds();
        var live = composers.Where(c => c.Header.UpdatedMs >= cutoffMs).ToList();
        ForgetMissing(live);
        var quiet = new HashSet<string>();
        var readings = new Dictionary<string, CursorReading>();
        // children first: a working subagent keeps the parent that waits on it from going quiet
        foreach (var child in live.Where(c => c.Header.ParentId is not null))
        {
            readings[child.Header.Id] = Track(child, now, childWorking: false);
        }

        var parentOf = live.ToDictionary(c => c.Header.Id, c => c.Header.ParentId);
        var children = live
            .Where(c => c.Header.ParentId is not null)
            .GroupBy(c => ParentChain.Root(c.Header.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(c => (Child(c, readings[c.Header.Id]), readings[c.Header.Id].RecencyAt))));

        foreach (var root in live.Where(c => c.Header.ParentId is null))
        {
            var kids = children.GetValueOrDefault(root.Header.Id) ?? ChildList.Empty;
            readings[root.Header.Id] = Track(root, now, childWorking: kids.Working > 0);
        }

        foreach (var (id, reading) in readings.Where(r => r.Value.MarkedActiveButQuiet))
        {
            quiet.Add(id);
        }

        RunMarkedActiveButQuiet = quiet;
        return live
            .Where(c => c.Header.ParentId is null)
            .Select(c => Snapshot(c, readings[c.Header.Id], now, children.GetValueOrDefault(c.Header.Id) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    // quiet is measured from the freshest sign of life: a stored write time, then a checkpoint or the last scan that saw
    // conversationState change (a row that stores no lastUpdatedAt). never from createdAt while a run is marked
    static CursorReading Read(CursorComposer composer, CursorTrack track, DateTimeOffset now, bool childWorking)
    {
        var header = composer.Header;
        var marked = composer.Generating;
        var recency = header.UpdatedKnown || !(marked || composer.Blocking)
            ? FromMs(header.UpdatedMs)
            : Latest(composer.CheckpointMs is { } checkpoint ? FromMs(checkpoint) : null, track.StateChangedAt);
        var quiet = childWorking ? TimeSpan.Zero : now - recency;
        if (composer.Blocking && quiet <= APPROVAL_STALE_AFTER)
        {
            return new CursorReading(SessionState.NeedsYou, recency, false);
        }

        return marked && quiet <= WORKING_STALE_AFTER
            ? new CursorReading(SessionState.Working, recency, false)
            : new CursorReading(SessionState.Idle, recency, marked);
    }

    static DateTimeOffset Latest(DateTimeOffset? a, DateTimeOffset b) => a is { } x && x > b ? x : b;

    CursorReading Track(CursorComposer composer, DateTimeOffset now, bool childWorking)
    {
        if (!_tracks.TryGetValue(composer.Header.Id, out var track))
        {
            _tracks[composer.Header.Id] = track = new CursorTrack();
        }

        track.Observe(composer.Detail?.BubbleCount ?? 0, composer.Header.UpdatedMs, composer.Detail?.StateLength, now);
        var reading = Read(composer, track, now, childWorking);
        track.SetState(reading.State, reading.RecencyAt);
        return reading;
    }

    void ForgetMissing(List<CursorComposer> live)
    {
        var ids = live.Select(c => c.Header.Id).ToHashSet();
        foreach (var gone in _tracks.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _tracks.Remove(gone);
        }
    }

    static ChildSession Child(CursorComposer composer, CursorReading reading) => new(
        Id: composer.Header.Id,
        Title: DisplayText.Title(FirstText(composer.Header.Name, composer.Header.SubagentType) ?? SUBAGENT_TITLE),
        State: reading.State,
        Activity: reading.State == SessionState.Idle ? null : composer.Detail?.Activity,
        StartedAt: FromMs(composer.Header.CreatedMs));

    SessionSnapshot Snapshot(CursorComposer composer, CursorReading reading, DateTimeOffset now, ChildList children)
    {
        var header = composer.Header;
        var detail = composer.Detail;
        var cwd = folders.FolderOf(header.WorkspaceId) ?? "";
        var project = cwd.Length > 0 ? CursorUriPath.Leaf(cwd) : "";
        var track = _tracks[header.Id];
        return new SessionSnapshot(
            Id: header.Id,
            Agent: AgentKind.Cursor,
            Title: DisplayText.Title(FirstText(header.Name, project) ?? UNTITLED),
            Cwd: cwd,
            Project: project,
            Branch: header.Branch,
            Model: detail?.Model,
            State: reading.State,
            StateSince: track.StateSince,
            StartedAt: header.CreatedMs > 0 ? FromMs(header.CreatedMs) : null,
            LastActivityAt: reading.RecencyAt,
            Activity: detail?.Activity,
            ContextTokens: detail?.ContextTokens,
            ContextWindow: detail?.ContextWindow,
            Subagents: children.Working,
            Pid: null,
            Entrypoint: ENTRYPOINT,
            Pulse: track.Pulse(now),
            Children: children.Children)
        {
            Trail = detail?.Trail ?? [],
        };
    }

    readonly record struct CursorReading(SessionState State, DateTimeOffset RecencyAt, bool MarkedActiveButQuiet);

    static string? FirstText(params string?[] candidates) => candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

    static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
}
