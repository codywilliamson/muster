using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Muster.Tests.Antigravity;

// writes a synthetic conversation_summaries.db into a fake ~/.gemini/antigravity. every value here is made up.
// the table shape matches what antigravity creates, minus the fts tables muster never reads
sealed class SummaryDbFile
{
    public const string DEFAULT_WORKSPACE = """["file:///work/demo-app"]""";
    public const string IDLE = "CASCADE_RUN_STATUS_IDLE";
    public const string RUNNING = "CASCADE_RUN_STATUS_RUNNING";

    const string CREATE_TABLE = """
        CREATE TABLE `conversation_summaries` (`conversation_id` text,`title` text NOT NULL DEFAULT "",`preview` text NOT NULL DEFAULT "",
        `step_count` integer NOT NULL DEFAULT 0,`last_modified_time` datetime NOT NULL,`workspace_uris` text NOT NULL,
        `status` text NOT NULL DEFAULT "",`source` text NOT NULL DEFAULT "",`project_id` text NOT NULL DEFAULT "",
        `agent_name` text NOT NULL DEFAULT "",`parent_conversation_id` text NOT NULL DEFAULT "",`nesting_depth` integer NOT NULL DEFAULT 0,
        `battle_id` text NOT NULL DEFAULT "",`winning_conversation_id` text NOT NULL DEFAULT "",`not_fully_idle` numeric NOT NULL DEFAULT false,
        `killed` numeric NOT NULL DEFAULT false,`last_user_input_time` datetime NOT NULL,`last_user_input_step_index` integer NOT NULL DEFAULT -1,
        `app_data_dir` text NOT NULL DEFAULT "",`raw_summary` blob,`group_id` text NOT NULL DEFAULT "",PRIMARY KEY (`conversation_id`))
        """;

    const string NEVER = "0001-01-01 00:00:00+00:00";

    public SummaryDbFile(TempDir dir)
    {
        FullPath = Path.Combine(dir.Path, "conversation_summaries.db");
        Execute("PRAGMA journal_mode=WAL;" + CREATE_TABLE);
    }

    public string FullPath { get; }

    public string ConnectionString => new SqliteConnectionStringBuilder { DataSource = FullPath, Pooling = false }.ToString();

    public SummaryDbFile Row(string id, DateTimeOffset lastModified, string status = IDLE, string title = "", string preview = "",
        int steps = 1, string workspaces = DEFAULT_WORKSPACE, string source = "", string agentName = "", string parentId = "",
        bool killed = false, DateTimeOffset? lastInput = null)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO conversation_summaries
            (conversation_id, title, preview, step_count, last_modified_time, workspace_uris, status, source, agent_name,
             parent_conversation_id, killed, last_user_input_time)
            VALUES ($id, $title, $preview, $steps, $modified, $workspaces, $status, $source, $agent, $parent, $killed, $input)
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$title", title);
        command.Parameters.AddWithValue("$preview", preview);
        command.Parameters.AddWithValue("$steps", steps);
        command.Parameters.AddWithValue("$modified", Format(lastModified));
        command.Parameters.AddWithValue("$workspaces", workspaces);
        command.Parameters.AddWithValue("$status", status);
        command.Parameters.AddWithValue("$source", source);
        command.Parameters.AddWithValue("$agent", agentName);
        command.Parameters.AddWithValue("$parent", parentId);
        command.Parameters.AddWithValue("$killed", killed ? 1 : 0);
        command.Parameters.AddWithValue("$input", lastInput is { } at ? Format(at) : NEVER);
        command.ExecuteNonQuery();
        return this;
    }

    // an open connection, like a running antigravity: while it lives, the wal and shm stay on disk
    public SqliteConnection Hold()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM conversation_summaries";
        command.ExecuteScalar();
        return connection;
    }

    public void Execute(string sql)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    // the same text shape go's sqlite driver writes: "2026-03-10 11:59:00.1234567+00:00"
    static string Format(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture);
}
