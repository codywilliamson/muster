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
        var cutoffMs = (now - window).ToUnixTimeMilliseconds();
        var live = composers.Where(c => c.Header.UpdatedMs >= cutoffMs).ToList();
        ForgetMissing(live);
        var states = live.ToDictionary(c => c.Header.Id, c => Track(c, now));

        var parentOf = live.ToDictionary(c => c.Header.Id, c => c.Header.ParentId);
        var children = live
            .Where(c => c.Header.ParentId is not null)
            .GroupBy(c => ParentChain.Root(c.Header.ParentId!, parentOf))
            .ToDictionary(g => g.Key, g => ChildList.From(g.Select(c => (Child(c, states[c.Header.Id]), FromMs(c.Header.UpdatedMs)))));

        return live
            .Where(c => c.Header.ParentId is null)
            .Select(c => Snapshot(c, states[c.Header.Id], now, children.GetValueOrDefault(c.Header.Id) ?? ChildList.Empty))
            .OrderByDescending(s => s.LastActivityAt)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    public static SessionState StateOf(CursorComposer composer, DateTimeOffset now)
    {
        var quiet = now - FromMs(composer.Header.UpdatedMs);
        if (composer.Blocking && quiet <= APPROVAL_STALE_AFTER)
        {
            return SessionState.NeedsYou;
        }

        return composer.Generating && quiet <= WORKING_STALE_AFTER ? SessionState.Working : SessionState.Idle;
    }

    SessionState Track(CursorComposer composer, DateTimeOffset now)
    {
        if (!_tracks.TryGetValue(composer.Header.Id, out var track))
        {
            _tracks[composer.Header.Id] = track = new CursorTrack();
        }

        var state = StateOf(composer, now);
        track.Observe(composer.Detail?.BubbleCount ?? 0, composer.Header.UpdatedMs, now);
        track.SetState(state, FromMs(composer.Header.UpdatedMs));
        return state;
    }

    void ForgetMissing(List<CursorComposer> live)
    {
        var ids = live.Select(c => c.Header.Id).ToHashSet();
        foreach (var gone in _tracks.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _tracks.Remove(gone);
        }
    }

    static ChildSession Child(CursorComposer composer, SessionState state) => new(
        Id: composer.Header.Id,
        Title: DisplayText.Title(FirstText(composer.Header.Name, composer.Header.SubagentType) ?? SUBAGENT_TITLE),
        State: state,
        Activity: state == SessionState.Idle ? null : composer.Detail?.Activity,
        StartedAt: FromMs(composer.Header.CreatedMs));

    SessionSnapshot Snapshot(CursorComposer composer, SessionState state, DateTimeOffset now, ChildList children)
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
            State: state,
            StateSince: track.StateSince,
            StartedAt: header.CreatedMs > 0 ? FromMs(header.CreatedMs) : null,
            LastActivityAt: FromMs(header.UpdatedMs),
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

    static string? FirstText(params string?[] candidates) => candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

    static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
}
