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

    public List<SessionSnapshot> Build(IReadOnlyList<CursorComposer> composers, DateTimeOffset now, TimeSpan window)
    {
        var cutoff = now - window;
        // a marked run with no lastUpdatedAt can be older than the window and still growing, so it is watched
        // (and its growth seen) before the window decides. createdAt alone never drops it
        var watched = composers.Where(c => c.Header.UpdatedMs >= cutoff.ToUnixTimeMilliseconds() || NoStoredWriteTime(c)).ToList();
        foreach (var composer in watched)
        {
            Observe(composer, now);
        }

        var live = InWindow(watched, cutoff);
        ForgetMissing(watched);
        var readings = new Dictionary<string, CursorReading>();
        // children first: a working subagent keeps the parent that waits on it from going quiet
        foreach (var child in live.Where(c => c.Header.ParentId is not null))
        {
            readings[child.Header.Id] = Track(child, now, workingChildAt: null);
        }

        var parentOf = live.ToDictionary(c => c.Header.Id, c => c.Header.ParentId);
        var children = live
            .Where(c => c.Header.ParentId is not null)
            .GroupBy(c => ParentChain.Root(c.Header.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(c => (Child(c, readings[c.Header.Id]), readings[c.Header.Id].RecencyAt))));

        var newestWorkingChild = live
            .Where(c => c.Header.ParentId is not null && readings[c.Header.Id].State == SessionState.Working)
            .GroupBy(c => ParentChain.Root(c.Header.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => g.Max(c => readings[c.Header.Id].RecencyAt));
        foreach (var root in live.Where(c => c.Header.ParentId is null))
        {
            readings[root.Header.Id] = Track(root, now, newestWorkingChild.TryGetValue(root.Header.Id, out var at) ? at : null);
        }

        return live
            .Where(c => c.Header.ParentId is null)
            .Select(c => Snapshot(c, readings[c.Header.Id], now, children.GetValueOrDefault(c.Header.Id) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    // quiet is measured from the freshest sign of life: a stored write time, else the later of a checkpoint and the last scan
    // that saw conversationState change, else createdAt (a row that stores no lastUpdatedAt). a first sighting adds nothing
    static CursorReading Read(CursorComposer composer, CursorTrack track, DateTimeOffset now, DateTimeOffset? workingChildAt)
    {
        var header = composer.Header;
        var marked = composer.Generating;
        // a parent waiting on a working subagent is as fresh as that subagent's last growth
        var recency = Recency(composer, track);
        if (composer.Generating && workingChildAt is { } childAt && childAt > recency)
        {
            recency = childAt;
        }

        var quiet = now - recency;
        if (composer.Blocking && quiet <= APPROVAL_STALE_AFTER)
        {
            return new CursorReading(SessionState.NeedsYou, recency, false);
        }

        return marked && quiet <= WORKING_STALE_AFTER
            ? new CursorReading(SessionState.Working, recency, false)
            : new CursorReading(SessionState.Idle, recency, marked);
    }

    static DateTimeOffset Recency(CursorComposer composer, CursorTrack track)
    {
        var header = composer.Header;
        var created = FromMs(header.UpdatedMs);
        if (header.UpdatedKnown || !(composer.Generating || composer.Blocking))
        {
            return created;
        }

        var checkpoint = composer.CheckpointMs is { } ms ? FromMs(ms) : created;
        return track.StateChangedAt is { } grew && grew > checkpoint ? grew : checkpoint;
    }

    static bool NoStoredWriteTime(CursorComposer c) => !c.Header.UpdatedKnown && (c.Generating || c.Blocking);

    // a composer is in the window by its freshest sign of life. a root that waits on one in the window stays with it
    List<CursorComposer> InWindow(List<CursorComposer> watched, DateTimeOffset cutoff)
    {
        var recent = watched.Where(c => Recency(c, _tracks[c.Header.Id]) >= cutoff).ToList();
        var parentOf = watched.ToDictionary(c => c.Header.Id, c => c.Header.ParentId);
        var waiting = recent
            .Where(c => c.Header.ParentId is not null)
            .Select(c => ParentChain.Root(c.Header.ParentId!, parentOf))
            .ToHashSet();
        return watched
            .Where(c => recent.Contains(c) || (waiting.Contains(c.Header.Id) && NoStoredWriteTime(c)))
            .ToList();
    }

    void Observe(CursorComposer composer, DateTimeOffset now)
    {
        if (!_tracks.TryGetValue(composer.Header.Id, out var track))
        {
            _tracks[composer.Header.Id] = track = new CursorTrack();
        }

        track.Observe(composer.Detail?.BubbleCount ?? 0, composer.Header.UpdatedMs, composer.Detail?.StateLength, now);
    }

    CursorReading Track(CursorComposer composer, DateTimeOffset now, DateTimeOffset? workingChildAt)
    {
        var track = _tracks[composer.Header.Id];
        var reading = Read(composer, track, now, workingChildAt);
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
            Stale = reading.MarkedActiveButQuiet,
        };
    }

    readonly record struct CursorReading(SessionState State, DateTimeOffset RecencyAt, bool MarkedActiveButQuiet);

    static string? FirstText(params string?[] candidates) => candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

    static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
}
