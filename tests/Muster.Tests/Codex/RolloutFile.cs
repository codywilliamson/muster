using System.Globalization;
using System.Text.Json;

namespace Muster.Tests.Codex;

// writes a synthetic codex rollout into a fake ~/.codex. every value here is made up.
// codex names the date folder and the file by local time, so localOffset plays the machine's zone
sealed class RolloutFile
{
    public const string DEFAULT_CWD = "/work/demo-app";

    readonly string _path;

    public RolloutFile(TempDir codex, DateTimeOffset startedAt, string id, string? parentId = null,
        string cwd = DEFAULT_CWD, string? branch = "feat/demo", string originator = "codex_cli_rs", TimeSpan localOffset = default,
        string? nickname = null, string? role = null)
    {
        var local = startedAt.ToOffset(localOffset);
        var folder = Path.Combine("sessions", local.ToString("yyyy"), local.ToString("MM"), local.ToString("dd"));
        var name = $"rollout-{local:yyyy-MM-dd'T'HH-mm-ss}-{id}.jsonl";
        _path = Path.Combine(codex.Path, folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var git = branch is null ? "{}" : $$"""{"branch":{{Quote(branch)}}}""";
        var parent = parentId is null ? "" : $$""","parent_thread_id":{{Quote(parentId)}}""";
        parent += nickname is null ? "" : $$""","agent_nickname":{{Quote(nickname)}}""";
        parent += role is null ? "" : $$""","agent_role":{{Quote(role)}}""";
        Line(startedAt, "session_meta",
            $$"""{"id":{{Quote(id)}},"cwd":{{Quote(cwd)}},"originator":{{Quote(originator)}},"git":{{git}}{{parent}}}""");
    }

    public string FullPath => _path;

    public RolloutFile TaskStarted(DateTimeOffset at, long window = 200_000) =>
        Event(at, $$"""{"type":"task_started","model_context_window":{{window}}}""");

    public RolloutFile TaskComplete(DateTimeOffset at, string? lastMessage = null) =>
        Event(at, lastMessage is null
            ? """{"type":"task_complete"}"""
            : $$"""{"type":"task_complete","last_agent_message":{{Quote(lastMessage)}}}""");

    public RolloutFile TurnAborted(DateTimeOffset at) => Event(at, """{"type":"turn_aborted","reason":"interrupted"}""");

    public RolloutFile TokenCount(DateTimeOffset at, long lastTotal, long? window = null)
    {
        var windowPart = window is null ? "" : $",\"model_context_window\":{window}";
        var usage = $$"""{"total_token_usage":{"total_tokens":{{lastTotal * 3}}},"last_token_usage":{"total_tokens":{{lastTotal}}}{{windowPart}}}""";
        return Event(at, $$"""{"type":"token_count","info":{{usage}}}""");
    }

    public RolloutFile TokenCountWithoutInfo(DateTimeOffset at) => Event(at, """{"type":"token_count","info":null,"rate_limits":{}}""");

    public RolloutFile TurnContext(DateTimeOffset at, string model) =>
        Line(at, "turn_context", $$"""{"model":{{Quote(model)}},"cwd":"/elsewhere","effort":"medium"}""");

    public RolloutFile UserMessage(DateTimeOffset at, string text) => Message(at, "user", "input_text", text);

    public RolloutFile AssistantMessage(DateTimeOffset at, string text) => Message(at, "assistant", "output_text", text);

    public RolloutFile FunctionCall(DateTimeOffset at, string name, string argumentsJson) =>
        Response(at, $$"""{"type":"function_call","name":{{Quote(name)}},"arguments":{{Quote(argumentsJson)}}}""");

    public RolloutFile CustomCall(DateTimeOffset at, string name, string input) =>
        Response(at, $$"""{"type":"custom_tool_call","name":{{Quote(name)}},"input":{{Quote(input)}}}""");

    public RolloutFile Reasoning(DateTimeOffset at) => Response(at, """{"type":"reasoning","summary":[]}""");

    public RolloutFile Event(DateTimeOffset at, string payloadJson) => Line(at, "event_msg", payloadJson);

    public RolloutFile Response(DateTimeOffset at, string payloadJson) => Line(at, "response_item", payloadJson);

    // appended as-is, no newline: for garbage and half-written lines
    public RolloutFile Raw(string text, bool newline = true)
    {
        File.AppendAllText(_path, newline ? text + "\n" : text);
        return this;
    }

    public RolloutFile Touch(DateTimeOffset writtenAt)
    {
        File.SetLastWriteTimeUtc(_path, writtenAt.UtcDateTime);
        return this;
    }

    RolloutFile Message(DateTimeOffset at, string role, string partType, string text) =>
        Response(at, $$"""{"type":"message","role":{{Quote(role)}},"content":[{"type":{{Quote(partType)}},"text":{{Quote(text)}}}]}""");

    public RolloutFile Line(DateTimeOffset at, string type, string payloadJson)
    {
        var stamp = at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        File.AppendAllText(_path, $$"""{"timestamp":"{{stamp}}","type":"{{type}}","payload":{{payloadJson}}}""" + "\n");
        return this;
    }

    static string Quote(string value) => JsonSerializer.Serialize(value);
}
