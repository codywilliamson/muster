namespace Muster.Sessions.Cursor;

// one composerHeaders row: cursor's own summary of a chat, kept small so the sidebar can list it.
// Generating is the header's unfinishedRunAt, which cursor sets only while status is "generating"
sealed record CursorHeader(
    string Id,
    string? WorkspaceId,
    string? Name,
    string? SubagentType,
    string? ParentId,
    long CreatedMs,
    long UpdatedMs,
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
    IReadOnlyList<TrailStep> Trail)
{
    public static readonly CursorDetail Unknown = new(null, false, null, null, null, 0, null, []);

    public bool IsGenerating => Status == CursorComposerJson.GENERATING;
}

// a header plus its detail, cached between scans
sealed record CursorComposer(CursorHeader Header, CursorDetail? Detail)
{
    // composer data wins; without it the header's run marker still says a turn is running
    public bool Generating => Detail?.IsGenerating ?? Header.Generating;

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
