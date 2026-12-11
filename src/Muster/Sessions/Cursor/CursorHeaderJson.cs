using System.Text.Json;

namespace Muster.Sessions.Cursor;

// parses a composerHeaders value ({"type":"head",...}). the indexed columns are passed in and win when set
static class CursorHeaderJson
{
    public static CursorHeader? Parse(string id, string? workspaceColumn, long? createdColumn, long? updatedColumn, string? subagentTypeColumn, string? json)
    {
        using var document = CursorJson.Parse(json);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        var created = createdColumn ?? CursorJson.Long(root, "createdAt") ?? 0;
        var stored = updatedColumn ?? CursorJson.Long(root, "lastUpdatedAt");
        var updated = stored ?? created;
        return new CursorHeader(
            Id: id,
            WorkspaceId: NullIfEmpty(workspaceColumn) ?? NullIfEmpty(CursorJson.String(root, "workspaceIdentifier", "id")),
            Name: CursorJson.String(root, "name"),
            SubagentType: NullIfEmpty(subagentTypeColumn) ?? NullIfEmpty(CursorJson.String(root, "subagentInfo", "subagentTypeName")),
            ParentId: NullIfEmpty(CursorJson.String(root, "subagentInfo", "parentComposerId")),
            CreatedMs: created,
            UpdatedMs: updated,
            UpdatedKnown: stored is not null,
            CheckpointMs: CursorJson.Long(root, "conversationCheckpointLastUpdatedAt"),
            Generating: CursorJson.Long(root, "unfinishedRunAt") is not null,
            Blocking: CursorJson.True(root, "hasBlockingPendingActions"),
            IsDraft: CursorJson.True(root, "isDraft"),
            Branch: Branch(root));
    }

    // cursor shows the first branch of the first tracked repo
    static string? Branch(JsonElement root)
    {
        var repo = CursorJson.First(CursorJson.Path(root, "trackedGitRepos"));
        var branch = repo is { } r ? CursorJson.First(CursorJson.Path(r, "branches")) : null;
        return branch is { ValueKind: JsonValueKind.String } b ? NullIfEmpty(b.GetString()) : null;
    }

    static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
