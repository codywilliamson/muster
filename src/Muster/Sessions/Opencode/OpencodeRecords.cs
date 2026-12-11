namespace Muster.Sessions.Opencode;

// one row of the session table
sealed record OpencodeSessionRow(string Id, string? ParentId, string Directory, string Title, long CreatedMs, long UpdatedMs);

// what the latest messages and parts of a session say about its current turn
sealed record OpencodeTurn(
    bool InProgress,
    bool AsksQuestion,
    long? StartedMs,
    long? CompletedMs,
    long TouchedMs,
    string? Model,
    long? ContextTokens,
    string? Activity)
{
    public static OpencodeTurn Empty(long touchedMs) => new(false, false, null, null, touchedMs, null, null, null);
}

// everything the snapshot builder needs for one session, cached between scans. Trail is oldest first
sealed record OpencodeSessionData(
    OpencodeSessionRow Row, string? Branch, OpencodeTurn Turn, IReadOnlyList<long> PartMs, IReadOnlyList<TrailStep> Trail);

enum OpencodeReadStatus
{
    Ok,
    // locked or briefly unopenable: keep the last good result and retry
    Busy,
    // missing table or column, unreadable file: nothing usable
    Broken,
}

sealed record OpencodeReadResult(OpencodeReadStatus Status, IReadOnlyList<OpencodeSessionData> Sessions)
{
    public static OpencodeReadResult Failed(OpencodeReadStatus status) => new(status, []);
}

sealed record OpencodeMessage(string Id, string Role, long CreatedMs, long UpdatedMs, long? CompletedMs, string? Model, long? ContextTokens);

enum OpencodePartKind
{
    Other,
    Tool,
    Text,
}

sealed record OpencodePart(OpencodePartKind Kind, string? Tool, string? Status, string? Activity, long UpdatedMs);
