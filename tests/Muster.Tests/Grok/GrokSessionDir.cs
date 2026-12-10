using System.Text.Json;

namespace Muster.Tests.Grok;

// writes a synthetic grok build session into a fake ~/.grok: sessions/<url-encoded cwd>/<id>/.
// the shapes follow xai-org/grok-build's persistence code. every value here is made up
sealed class GrokSessionDir
{
    public const string DEFAULT_CWD = "/work/demo-app";
    public const string DEFAULT_MODEL = "grok-build";

    readonly string _id;
    readonly string _cwd;

    public GrokSessionDir(TempDir grok, string id, string cwd = DEFAULT_CWD)
    {
        _id = id;
        _cwd = cwd;
        FullPath = Path.Combine(grok.Path, "sessions", Uri.EscapeDataString(cwd), id);
        Directory.CreateDirectory(FullPath);
    }

    public string FullPath { get; }

    string UpdatesPath => Path.Combine(FullPath, "updates.jsonl");

    public GrokSessionDir Summary(DateTimeOffset createdAt, string? title = "Demo session", string model = DEFAULT_MODEL,
        string? branch = "feat/demo", string? parentId = null, string? kind = null, int messages = 4, string sessionSummary = "")
    {
        var stamp = Quote(createdAt.UtcDateTime.ToString("O"));
        var optional = Field("generated_title", title) + Field("head_branch", branch)
            + Field("parent_session_id", parentId) + Field("session_kind", kind);
        // pretty-printed like the real file
        File.WriteAllText(Path.Combine(FullPath, "summary.json"), $$"""
            {
              "info": { "id": {{Quote(_id)}}, "cwd": {{Quote(_cwd)}} },
              "session_summary": {{Quote(sessionSummary)}},
              "created_at": {{stamp}},
              "updated_at": {{stamp}},
              "num_messages": {{messages}},
              "current_model_id": {{Quote(model)}}{{optional}}
            }
            """);
        return this;
    }

    static string Field(string name, string? value) => value is null ? "" : $",\n  \"{name}\": {Quote(value)}";

    public GrokSessionDir Signals(long contextTokens, long contextWindow)
    {
        File.WriteAllText(Path.Combine(FullPath, "signals.json"),
            $$"""{"turnCount":2,"contextTokensUsed":{{contextTokens}},"contextWindowTokens":{{contextWindow}},"modelsUsed":["{{DEFAULT_MODEL}}"]}""");
        return this;
    }

    public GrokSessionDir UserMessage(DateTimeOffset at, string text) =>
        Acp(at, $$$"""{"sessionUpdate":"user_message_chunk","content":{"type":"text","text":{{{Quote(text)}}}}}""");

    public GrokSessionDir AgentMessage(DateTimeOffset at, string text, long? totalTokens = null)
    {
        var meta = totalTokens is null ? "" : $$""","_meta":{"totalTokens":{{totalTokens}},"promptId":"p1"}""";
        return Line(at, "session/update",
            $$$"""{"sessionId":{{{Quote(_id)}}},"update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":{{{Quote(text)}}}}}{{{meta}}}}""");
    }

    public GrokSessionDir Thought(DateTimeOffset at) =>
        Acp(at, """{"sessionUpdate":"agent_thought_chunk","content":{"type":"text","text":"thinking"}}""");

    public GrokSessionDir ToolCall(DateTimeOffset at, string name, string rawInputJson) =>
        Acp(at, $$"""{"sessionUpdate":"tool_call","toolCallId":"call-1","title":{{Quote(name)}},"kind":"other","status":"pending","rawInput":{{rawInputJson}}}""");

    public GrokSessionDir TurnCompleted(DateTimeOffset at, string? agentResult = null)
    {
        var result = agentResult is null ? "" : $$""","agent_result":{{Quote(agentResult)}}""";
        return Xai(at, $$"""{"sessionUpdate":"turn_completed","prompt_id":"p1","stop_reason":"end_turn"{{result}}}""");
    }

    public GrokSessionDir SummaryGenerated(DateTimeOffset at) =>
        Xai(at, """{"sessionUpdate":"session_summary_generated","session_summary":"ignored"}""");

    // appended as-is: for garbage and half-written lines
    public GrokSessionDir Raw(string text, bool newline = true)
    {
        File.AppendAllText(UpdatesPath, newline ? text + "\n" : text);
        return this;
    }

    // every file and the session dir itself get this write time, the way a live session leaves them
    public GrokSessionDir Touch(DateTimeOffset writtenAt)
    {
        foreach (var file in Directory.EnumerateFiles(FullPath))
        {
            File.SetLastWriteTimeUtc(file, writtenAt.UtcDateTime);
        }

        Directory.SetLastWriteTimeUtc(FullPath, writtenAt.UtcDateTime);
        return this;
    }

    GrokSessionDir Acp(DateTimeOffset at, string updateJson) =>
        Line(at, "session/update", $$"""{"sessionId":{{Quote(_id)}},"update":{{updateJson}}}""");

    GrokSessionDir Xai(DateTimeOffset at, string updateJson) =>
        Line(at, "_x.ai/session/update", $$"""{"sessionId":{{Quote(_id)}},"update":{{updateJson}}}""");

    GrokSessionDir Line(DateTimeOffset at, string method, string paramsJson) =>
        Raw($$"""{"timestamp":{{at.ToUnixTimeSeconds()}},"method":{{Quote(method)}},"params":{{paramsJson}}}""");

    static string Quote(string value) => JsonSerializer.Serialize(value);
}
