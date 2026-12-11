using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Muster.Tests.Cursor;

// a synthetic cursor user-data dir: User/globalStorage/state.vscdb plus workspaceStorage folders. every row is hand-written
sealed class CursorUserData
{
    public const string SCHEMA = """
        CREATE TABLE ItemTable (key TEXT UNIQUE ON CONFLICT REPLACE, value BLOB);
        CREATE TABLE cursorDiskKV (key TEXT UNIQUE ON CONFLICT REPLACE, value BLOB);
        CREATE TABLE composerHeaders (composerId TEXT PRIMARY KEY, workspaceId TEXT, createdAt INTEGER, lastUpdatedAt INTEGER,
            isArchived INTEGER, isSubagent INTEGER, recency INTEGER, checkpointAt INTEGER, subagentTypeName TEXT, value TEXT);
        CREATE INDEX idx_composerHeaders_1 ON composerHeaders (recency, composerId);
        """;

    CursorUserData(string root) => Root = root;

    public string Root { get; }

    public string DbPath => DbPathUnder(Root);

    public static string DbPathUnder(string root) => Path.Combine(root, "User", "globalStorage", "state.vscdb");

    public static CursorUserData Create(TempDir dir, string schema = SCHEMA)
    {
        var data = new CursorUserData(dir.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(data.DbPath)!);
        data.Run(schema);
        return data;
    }

    public static long Ms(DateTimeOffset time) => time.ToUnixTimeMilliseconds();

    public void Workspace(string id, string workspaceJson)
    {
        var dir = Path.Combine(Root, "User", "workspaceStorage", id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "workspace.json"), workspaceJson);
    }

    public void Folder(string id, string folderUri) => Workspace(id, $"{{\"folder\":{Quote(folderUri)}}}");

    public void Add(FakeComposer c)
    {
        var bubbleIds = c.Bubbles.Select((_, i) => $"{c.Id}-b{i}").ToList();
        Run("""
            INSERT INTO composerHeaders (composerId, workspaceId, createdAt, lastUpdatedAt, isArchived, isSubagent, recency, checkpointAt, subagentTypeName, value)
            VALUES ($a, $b, $c, $d, $e, $f, $g, NULL, $h, $i)
            """,
            c.Id, c.Workspace, CreatedMs(c), c.NoUpdatedAt ? null : Ms(c.Updated), c.Archived ? 1 : 0, c.Parent is null ? 0 : 1, Ms(c.Updated),
            c.SubagentType ?? "", HeaderJson(c));
        if (c.ComposerData is { } raw)
        {
            Put($"composerData:{c.Id}", raw);
        }
        else
        {
            Put($"composerData:{c.Id}", ComposerJson(c, bubbleIds));
        }

        for (var i = 0; i < c.Bubbles.Count; i++)
        {
            Put($"bubbleId:{c.Id}:{bubbleIds[i]}", c.Bubbles[i].Json(bubbleIds[i]));
        }
    }

    // a row with no lastUpdatedAt was last stamped at spawn, so its created time is the time given
    static long CreatedMs(FakeComposer c) => c.NoUpdatedAt ? Ms(c.Updated) : Ms(c.Updated) - 60_000;

    public void Put(string key, string value) => Run("INSERT INTO cursorDiskKV (key, value) VALUES ($a, $b)", key, value);

    static string HeaderJson(FakeComposer c)
    {
        var parts = new List<string>
        {
            "\"type\":\"head\"",
            $"\"composerId\":{Quote(c.Id)}",
            $"\"createdAt\":{CreatedMs(c)}",
            $"\"hasBlockingPendingActions\":{Bool(c.Blocking)}",
            $"\"isDraft\":{Bool(c.Draft)}",
            $"\"workspaceIdentifier\":{{\"id\":{Quote(c.Workspace ?? "")}}}",
        };
        if (!c.NoUpdatedAt)
        {
            parts.Add($"\"lastUpdatedAt\":{Ms(c.Updated)}");
        }

        if (c.CheckpointAt is { } checkpoint)
        {
            parts.Add($"\"conversationCheckpointLastUpdatedAt\":{Ms(checkpoint)}");
        }

        if (c.Name is { } name)
        {
            parts.Add($"\"name\":{Quote(name)}");
        }

        if (c.HeaderUnfinishedRun ?? c.Status == "generating")
        {
            parts.Add($"\"unfinishedRunAt\":{Ms(c.Updated)}");
        }

        if (c.Parent is { } parent)
        {
            parts.Add($"\"subagentInfo\":{{\"parentComposerId\":{Quote(parent)},\"subagentTypeName\":{Quote(c.SubagentType ?? "")}}}");
        }

        if (c.Branch is { } branch)
        {
            parts.Add($"\"trackedGitRepos\":[{{\"repoPath\":\"/work\",\"branches\":[{Quote(branch)}]}}]");
        }

        return "{" + string.Join(",", parts) + "}";
    }

    static string ComposerJson(FakeComposer c, List<string> bubbleIds)
    {
        var headers = string.Join(",", bubbleIds.Select((id, i) => $"{{\"bubbleId\":{Quote(id)},\"type\":{c.Bubbles[i].Type}}}"));
        var parts = new List<string>
        {
            "\"_v\":10",
            $"\"composerId\":{Quote(c.Id)}",
            $"\"status\":{Quote(c.Status)}",
            $"\"createdAt\":{CreatedMs(c)}",
            $"\"fullConversationHeadersOnly\":[{headers}]",
            "\"generatingBubbleIds\":[]",
            $"\"hasBlockingPendingActions\":{Bool(c.Blocking)}",
        };
        if (!c.NoUpdatedAt)
        {
            parts.Add($"\"lastUpdatedAt\":{Ms(c.Updated)}");
        }

        if (c.DataUnfinishedRun ?? c.Status == "generating")
        {
            parts.Add($"\"unfinishedRunAt\":{Ms(c.Updated)}");
        }

        if (c.StateLength is { } stateLength)
        {
            parts.Add($"\"conversationState\":{Quote(new string('x', stateLength))}");
        }

        if (c.Model is { } model)
        {
            parts.Add($"\"modelConfig\":{{\"modelName\":{Quote(model)},\"maxMode\":false}}");
        }

        if (c.ContextUsed is { } used)
        {
            parts.Add($"\"contextTokensUsed\":{used},\"contextTokenLimit\":{c.ContextLimit ?? 0}");
        }

        return "{" + string.Join(",", parts) + "}";
    }

    public static string Quote(string text) => "\"" + JsonEncodedText.Encode(text).ToString() + "\"";

    static string Bool(bool value) => value ? "true" : "false";

    // an open connection, like a running cursor: while it lives, the wal and shm stay on disk
    public SqliteConnection Hold()
    {
        var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master";
        command.ExecuteScalar();
        return connection;
    }

    public void Run(string sql, params object?[] values)
    {
        using var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters.AddWithValue("$" + (char)('a' + i), values[i] ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }
}

// one composer as the fixture writes it. Status is cursor's composer status: none, generating, completed, aborted
sealed record FakeComposer(string Id, DateTimeOffset Updated)
{
    public string? Workspace { get; init; } = "ws1";
    public string? Name { get; init; } = "a title";
    public string Status { get; init; } = "completed";
    public bool Blocking { get; init; }
    public bool Draft { get; init; }
    public bool Archived { get; init; }
    public string? Parent { get; init; }
    public string? SubagentType { get; init; }
    public string? Branch { get; init; }
    public string? Model { get; init; } = "demo-model";
    public long? ContextUsed { get; init; }
    public long? ContextLimit { get; init; }
    // the observed subagent shape: no lastUpdatedAt anywhere, so Updated only stamps the spawn
    public bool NoUpdatedAt { get; init; }
    // the run marker in the header row and in composerData. null follows Status == generating, like before
    public bool? HeaderUnfinishedRun { get; init; }
    public bool? DataUnfinishedRun { get; init; }
    public DateTimeOffset? CheckpointAt { get; init; }
    // length of composerData.conversationState, the chat's growing blob. null writes none
    public int? StateLength { get; init; }
    public IReadOnlyList<FakeBubble> Bubbles { get; init; } = [];
    // raw composerData value, replaces the generated one (for garbage tests)
    public string? ComposerData { get; init; }
}

// a bubble: type 1 is the user, 2 the assistant
sealed record FakeBubble(int Type, string? Text, string? Tool = null, string? RawArgs = null)
{
    // cursor's own iso stamp on the bubble. null writes none, like older storage
    public DateTimeOffset? CreatedAt { get; init; }

    public static FakeBubble User(string text) => new(1, text);

    public static FakeBubble Reply(string text) => new(2, text);

    public static FakeBubble ToolCall(string tool, string rawArgs) => new(2, "", tool, rawArgs);

    public string Json(string id)
    {
        var tool = Tool is null
            ? ""
            : $",\"toolFormerData\":{{\"name\":{Q(Tool)},\"status\":\"completed\",\"rawArgs\":{Q(RawArgs ?? "")}}}";
        var created = CreatedAt is { } at ? $",\"createdAt\":{Q(at.UtcDateTime.ToString("O"))}" : "";
        return $"{{\"_v\":2,\"type\":{Type},\"bubbleId\":{Q(id)},\"text\":{Q(Text ?? "")}{created}{tool}}}";
    }

    static string Q(string text) => CursorUserData.Quote(text);
}
