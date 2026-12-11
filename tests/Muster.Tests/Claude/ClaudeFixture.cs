using System.Text.Json;
using Muster.Sessions;
using Muster.Sessions.Claude;

namespace Muster.Tests.Claude;

// a fake ~/.claude in a temp dir, filled with hand-written synthetic sessions
sealed class ClaudeFixture : IDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public const string SESSION_ID = "11111111-aaaa-bbbb-cccc-000000000001";
    public const string CWD = "/work/demo-app";

    readonly TempDir _dir = TempDir.Create();
    public HashSet<int> AlivePids { get; } = [];
    // what the source asked the probe: pid -> the registry's startedAt
    public Dictionary<int, DateTimeOffset?> ProbedStarts { get; } = [];

    public string Root => _dir.Path;

    public ClaudeSessionSource Source() => new(Root, Probe, TimeSpan.FromMinutes(5));

    bool Probe(int pid, DateTimeOffset? registeredAt)
    {
        ProbedStarts[pid] = registeredAt;
        return AlivePids.Contains(pid);
    }

    public string Registry(int pid, string status, string sessionId = SESSION_ID, string cwd = CWD, string? name = null, bool alive = true)
    {
        if (alive)
        {
            AlivePids.Add(pid);
        }

        var nameField = name is null ? "" : $",\"name\":{Str(name)}";
        var json = $$$"""
            {"pid":{{{pid}}},"sessionId":"{{{sessionId}}}","cwd":{{{Str(cwd)}}},"startedAt":{{{Ms(Now.AddHours(-1))}}},"kind":"interactive","entrypoint":"cli","status":"{{{status}}}","updatedAt":{{{Ms(Now.AddSeconds(-5))}}},"statusUpdatedAt":{{{Ms(Now.AddSeconds(-30))}}}{{{nameField}}},"unknownField":{"nested":[1,2]}}
            """;
        return _dir.Write($"sessions/{pid}.json", json);
    }

    public string TranscriptPath(string sessionId = SESSION_ID, string cwd = CWD) =>
        Path.Combine(Root, "projects", TranscriptLocator.Slug(cwd), sessionId + ".jsonl");

    public void Append(string line, string sessionId = SESSION_ID, string cwd = CWD) => AppendRaw(line + "\n", sessionId, cwd);

    public void AppendRaw(string text, string sessionId = SESSION_ID, string cwd = CWD)
    {
        var path = TranscriptPath(sessionId, cwd);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, text);
    }

    public void Overwrite(string text) => File.WriteAllText(TranscriptPath(), text);

    public SessionSnapshot ScanOne() => Source().Scan(Now).Sessions.Single();

    public string SubagentsFolder => Path.Combine(Path.ChangeExtension(TranscriptPath(), null), "subagents");

    // a synthetic subagent: meta.json plus a transcript of the given lines, both last written at writtenAt
    public void Subagent(string agentId, string description, string toolUseId, DateTimeOffset writtenAt, bool finished = false,
        string shape = "background", params string[] lines)
    {
        Directory.CreateDirectory(SubagentsFolder);
        var finishedField = finished ? ",\"finished\":true" : "";
        var meta = $$$"""{"agentType":"general-purpose","description":{{{Str(description)}}},"toolUseId":"{{{toolUseId}}}","spawnDepth":1,"requestShape":"{{{shape}}}"{{{finishedField}}}}""";
        var metaPath = Path.Combine(SubagentsFolder, $"agent-{agentId}.meta.json");
        var transcriptPath = Path.Combine(SubagentsFolder, $"agent-{agentId}.jsonl");
        File.WriteAllText(metaPath, meta);
        File.WriteAllText(transcriptPath, string.Concat(lines.Select(l => l + "\n")));
        File.SetLastWriteTimeUtc(metaPath, writtenAt.UtcDateTime);
        File.SetLastWriteTimeUtc(transcriptPath, writtenAt.UtcDateTime);
    }

    public static string Str(string value) => $"\"{JsonEncodedText.Encode(value)}\"";

    public static long Ms(DateTimeOffset at) => at.ToUnixTimeMilliseconds();

    static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

    public static string Assistant(string blockJson, int input = 10, int cacheRead = 0, int cacheCreate = 0, string model = "model-x", DateTimeOffset? at = null, string branch = "main", bool sidechain = false) =>
        $$$"""{"type":"assistant","isSidechain":{{{(sidechain ? "true" : "false")}}},"gitBranch":"{{{branch}}}","timestamp":"{{{Stamp(at ?? Now.AddSeconds(-10))}}}","message":{"model":"{{{model}}}","role":"assistant","usage":{"input_tokens":{{{input}}},"cache_read_input_tokens":{{{cacheRead}}},"cache_creation_input_tokens":{{{cacheCreate}}},"output_tokens":3,"server_tool_use":{"web_search_requests":0}},"content":[{{{blockJson}}}]}}""";

    public static string AssistantText(string text, DateTimeOffset? at = null) => Assistant($$$"""{"type":"text","text":{{{Str(text)}}}}""", at: at);

    public static string ToolUse(string name, string inputJson, string id = "tool-1", DateTimeOffset? at = null) =>
        Assistant($$$"""{"type":"tool_use","id":"{{{id}}}","name":"{{{name}}}","input":{{{inputJson}}}}""", at: at);

    public static string UserPrompt(string text, DateTimeOffset? at = null) =>
        $$$"""{"type":"user","isSidechain":false,"timestamp":"{{{Stamp(at ?? Now.AddSeconds(-20))}}}","message":{"role":"user","content":{{{Str(text)}}}}}""";

    public static string ToolResult(string id = "tool-1", DateTimeOffset? at = null) =>
        $$$"""{"type":"user","isSidechain":false,"timestamp":"{{{Stamp(at ?? Now.AddSeconds(-5))}}}","message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"{{{id}}}","content":"ok"}]}}""";

    public static string CustomTitle(string title) => $$$"""{"type":"custom-title","customTitle":{{{Str(title)}}},"sessionId":"{{{SESSION_ID}}}"}""";

    public static string LastPrompt(string text) => $$$"""{"type":"last-prompt","lastPrompt":{{{Str(text)}}},"sessionId":"{{{SESSION_ID}}}"}""";

    public void Dispose() => _dir.Dispose();
}
