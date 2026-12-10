using Microsoft.Data.Sqlite;

namespace Muster.Tests.Opencode;

// a synthetic opencode.db with just the columns the source reads. every row is hand-written
sealed class OpencodeDb
{
    const string SCHEMA = """
        CREATE TABLE workspace (id text PRIMARY KEY, branch text);
        CREATE TABLE session (id text PRIMARY KEY, parent_id text, workspace_id text, directory text NOT NULL,
            title text NOT NULL, time_created integer NOT NULL, time_updated integer NOT NULL);
        CREATE TABLE message (id text PRIMARY KEY, session_id text NOT NULL, time_created integer NOT NULL,
            time_updated integer NOT NULL, data text NOT NULL);
        CREATE TABLE part (id text PRIMARY KEY, message_id text NOT NULL, session_id text NOT NULL,
            time_created integer NOT NULL, time_updated integer NOT NULL, data text NOT NULL);
        """;

    int _counter;

    OpencodeDb(string directory) => Directory = directory;

    public string Directory { get; }

    public string DbPath => Path.Combine(Directory, "opencode.db");

    public static OpencodeDb Create(TempDir dir, string schema = SCHEMA)
    {
        var db = new OpencodeDb(dir.Path);
        db.Run(schema);
        return db;
    }

    public static long Ms(DateTimeOffset time) => time.ToUnixTimeMilliseconds();

    public void Session(string id, DateTimeOffset updated, string? parent = null, string? title = "a title",
        string directory = "/work/demo", string? workspace = null) =>
        Run("INSERT INTO session (id, parent_id, workspace_id, directory, title, time_created, time_updated) VALUES ($a, $b, $c, $d, $e, $f, $g)",
            id, parent, workspace, directory, title, Ms(updated) - 60_000, Ms(updated));

    public void Workspace(string id, string branch) => Run("INSERT INTO workspace (id, branch) VALUES ($a, $b)", id, branch);

    public string User(string session, DateTimeOffset at) =>
        Message(session, at, """{"role":"user","time":{"created":1},"model":{"providerID":"p","modelID":"user-model"}}""");

    // completed null leaves the reply in progress
    public string Assistant(string session, DateTimeOffset at, DateTimeOffset? completed, string model = "demo-model",
        int input = 0, int cacheRead = 0, int cacheWrite = 0)
    {
        var done = completed is null ? "" : $",\"completed\":{Ms(completed.Value)}";
        var tokens = $"\"tokens\":{{\"input\":{input},\"output\":5,\"reasoning\":0,\"cache\":{{\"read\":{cacheRead},\"write\":{cacheWrite}}}}}";
        return Message(session, at, $$"""{"role":"assistant","modelID":"{{model}}","providerID":"p","time":{"created":{{Ms(at)}}{{done}}},{{tokens}}}""");
    }

    public string Message(string session, DateTimeOffset at, string data)
    {
        var id = $"msg_{++_counter:D6}";
        Run("INSERT INTO message (id, session_id, time_created, time_updated, data) VALUES ($a, $b, $c, $d, $e)",
            id, session, Ms(at), Ms(at), data);
        return id;
    }

    public void ToolPart(string session, string message, DateTimeOffset at, string tool, string status, string inputJson) =>
        Part(session, message, at, $$$"""{"type":"tool","tool":"{{{tool}}}","callID":"c","state":{"status":"{{{status}}}","input":{{{inputJson}}}}}""");

    public void TextPart(string session, string message, DateTimeOffset at, string text) =>
        Part(session, message, at, $$"""{"type":"text","text":"{{text}}"}""");

    public void Part(string session, string message, DateTimeOffset at, string data) =>
        Run("INSERT INTO part (id, message_id, session_id, time_created, time_updated, data) VALUES ($a, $b, $c, $d, $e, $f)",
            $"prt_{++_counter:D6}", message, session, Ms(at), Ms(at), data);

    // an open connection, like a running opencode: while it lives, the wal and shm stay on disk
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
