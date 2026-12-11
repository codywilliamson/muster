namespace Muster.Sessions.Cursor;

// one composerHeaders row: cursor's own summary of a chat, kept small so the sidebar can list it.
// Generating is the header's unfinishedRunAt. a subagent's row can carry it while status is "aborted" or "none", so it is a run marker,
// not a status. UpdatedMs falls back to createdAt, so UpdatedKnown says whether a real lastUpdatedAt was stored
sealed record CursorHeader(
    string Id,
    string? WorkspaceId,
    string? Name,
    string? SubagentType,
    string? ParentId,
    long CreatedMs,
    long UpdatedMs,
    bool UpdatedKnown,
    long? CheckpointMs,
    bool Generating,
    bool Blocking,
    bool IsDraft,
    string? Branch);

// what composerData:<id> and its newest bubbles add to the header. null fields were not stored. Trail is oldest first
sealed record CursorDetail(
    string? Status,
    bool Blocking,
    string? Model,
    long? ContextTokens,
    long? ContextWindow,
    int BubbleCount,
    string? Activity,
    IReadOnlyList<TrailStep> Trail,
    bool UnfinishedRun = false,
    long? CheckpointMs = null,
    long? StateLength = null)
{
    public static readonly CursorDetail Unknown = new(null, false, null, null, null, 0, null, []);

    public bool IsGenerating => Status == CursorComposerJson.GENERATING;
}

// a header plus its detail, cached between scans
sealed record CursorComposer(CursorHeader Header, CursorDetail? Detail)
{
    // a run marker in the header or composerData, or status generating. a stale status (aborted, none) never hides a marker
    public bool Generating => Header.Generating || Detail is { UnfinishedRun: true } or { IsGenerating: true };

    public long? CheckpointMs => Header.CheckpointMs ?? Detail?.CheckpointMs;

    public bool Blocking => Header.Blocking || Detail?.Blocking == true;
}

enum CursorReadStatus
{
    Ok,
    // locked or briefly unopenable: keep the last good result and retry
    Busy,
    // missing table or column, unreadable file: nothing usable
    Broken,
}

sealed record CursorReadResult(CursorReadStatus Status, IReadOnlyList<CursorComposer> Composers)
{
    public static CursorReadResult Failed(CursorReadStatus status) => new(status, []);
}
