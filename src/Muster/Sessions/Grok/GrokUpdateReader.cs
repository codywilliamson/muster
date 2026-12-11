using System.Text.Json;

namespace Muster.Sessions.Grok;

// folds updates.jsonl lines into the live turn. each line is {"timestamp":<unix s>,"method":..,"params":{"update":{"sessionUpdate":..}}}.
// a bad line is skipped, never thrown
static class GrokUpdateReader
{
    const string METHOD_ACP = "session/update";
    const string METHOD_XAI = "_x.ai/session/update";

    const string UPDATE_USER_CHUNK = "user_message_chunk";
    const string UPDATE_AGENT_CHUNK = "agent_message_chunk";
    const string UPDATE_THOUGHT_CHUNK = "agent_thought_chunk";
    const string UPDATE_TOOL_CALL = "tool_call";
    const string UPDATE_TOOL_CALL_UPDATE = "tool_call_update";
    const string UPDATE_TURN_COMPLETED = "turn_completed";

    // grok persists some injected context as user chunks; real prompts don't open with a tag
    const char INJECTED_PREFIX = '<';

    public static void Apply(GrokSessionState state, ReadOnlySpan<byte> line)
    {
        using var doc = GrokJson.ParseObject(line);
        if (doc is null)
        {
            return;
        }

        var root = doc.RootElement;
        DateTimeOffset? stamp = GrokJson.Long(root, "timestamp") is { } seconds and > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
        if (stamp is { } at)
        {
            state.LineSeconds.Enqueue(at.ToUnixTimeSeconds());
        }

        if (!GrokJson.TryObject(root, "params", out var parameters) || !GrokJson.TryObject(parameters, "update", out var update))
        {
            return;
        }

        var kind = GrokJson.String(update, "sessionUpdate");
        switch (GrokJson.String(root, "method"))
        {
            case METHOD_ACP:
                ApplyAcp(state, parameters, update, kind, stamp);
                break;
            case METHOD_XAI when kind == UPDATE_TURN_COMPLETED:
                state.TurnActive = false;
                state.StateSince = stamp ?? state.StateSince;
                var result = GrokActivityText.Snippet(GrokJson.String(update, "agent_result"));
                state.Activity = result.Length > 0 ? result : null;
                AddToTrail(state, result, stamp);
                break;
        }
    }

    static void ApplyAcp(GrokSessionState state, JsonElement parameters, JsonElement update, string? kind, DateTimeOffset? stamp)
    {
        switch (kind)
        {
            case UPDATE_USER_CHUNK:
                var prompt = ContentText(update);
                if (prompt is not null && !prompt.StartsWith(INJECTED_PREFIX))
                {
                    state.FirstUserText ??= prompt;
                }

                if (!state.TurnActive)
                {
                    state.Activity = null;
                }

                OpenTurn(state, stamp);
                break;
            case UPDATE_AGENT_CHUNK:
                OpenTurn(state, stamp);
                SetActivity(state, GrokActivityText.Snippet(ContentText(update)));
                ApplyContextSize(state, parameters);
                break;
            case UPDATE_TOOL_CALL:
                OpenTurn(state, stamp);
                var rawInput = update.TryGetProperty("rawInput", out var input) ? input : default;
                var call = GrokActivityText.ToolCall(GrokJson.String(update, "title") ?? "tool", rawInput);
                SetActivity(state, call);
                AddToTrail(state, call, stamp);
                break;
            case UPDATE_THOUGHT_CHUNK or UPDATE_TOOL_CALL_UPDATE:
                OpenTurn(state, stamp);
                break;
        }
    }

    // anything the agent writes means a turn is running, even if its prompt was before the tail's first read
    static void OpenTurn(GrokSessionState state, DateTimeOffset? stamp)
    {
        if (state.TurnActive)
        {
            return;
        }

        state.TurnActive = true;
        state.StateSince = stamp ?? state.StateSince;
    }

    // _meta.totalTokens on a streamed chunk is the running context size
    static void ApplyContextSize(GrokSessionState state, JsonElement parameters)
    {
        if (GrokJson.TryObject(parameters, "_meta", out var meta) && GrokJson.Long(meta, "totalTokens") is { } total and > 0)
        {
            state.ContextTokens = total;
        }
    }

    static void SetActivity(GrokSessionState state, string text)
    {
        if (text.Length > 0)
        {
            state.Activity = text;
        }
    }

    // tool calls and the turn's result only: a reply is streamed in chunks, each a fragment, and would fill the trail.
    // a line with no timestamp can't be placed, so it is left out
    static void AddToTrail(GrokSessionState state, string text, DateTimeOffset? stamp)
    {
        if (stamp is { } at)
        {
            state.Trail.Add(at, text);
        }
    }

    static string? ContentText(JsonElement update)
    {
        var text = GrokJson.TryObject(update, "content", out var content) ? GrokJson.String(content, "text") : null;
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
