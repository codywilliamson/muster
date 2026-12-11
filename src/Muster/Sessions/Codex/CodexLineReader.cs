using System.Text.Json;

namespace Muster.Sessions.Codex;

// folds rollout lines into a CodexRolloutState. a bad line is skipped, never thrown
static class CodexLineReader
{
    const string TYPE_SESSION_META = "session_meta";
    const string TYPE_TURN_CONTEXT = "turn_context";
    const string TYPE_EVENT = "event_msg";
    const string TYPE_RESPONSE = "response_item";

    const string EVENT_TASK_STARTED = "task_started";
    const string EVENT_TASK_COMPLETE = "task_complete";
    const string EVENT_TURN_ABORTED = "turn_aborted";
    const string EVENT_TOKEN_COUNT = "token_count";
    const string EVENT_USER_MESSAGE = "user_message";
    const string EVENT_AGENT_MESSAGE = "agent_message";

    const string ITEM_MESSAGE = "message";
    const string ITEM_FUNCTION_CALL = "function_call";
    const string ITEM_CUSTOM_CALL = "custom_tool_call";

    const string ROLE_USER = "user";
    const string ROLE_ASSISTANT = "assistant";

    // blocks codex injects as "user" messages before the real prompt
    static readonly string[] INJECTED_PREFIXES =
    [
        "# AGENTS.md",
        "<environment_context",
        "<user_instructions",
        "<INSTRUCTIONS",
        "<permissions",
        "<skills",
        "<collaboration_mode",
        "<turn_aborted",
        "<user_shell_command",
    ];

    // head read: who this file is (first session_meta) and the first real prompt
    public static void ReadIdentity(CodexRolloutState state, ReadOnlySpan<byte> line)
    {
        if (!TryParse(line, out var doc))
        {
            return;
        }

        using (doc)
        {
            var root = doc.RootElement;
            var type = CodexJson.String(root, "type");
            if (type == TYPE_SESSION_META && state.Id is null && CodexJson.TryObject(root, "payload", out var payload))
            {
                ReadMeta(state, root, payload);
            }
            else if (state.FirstUserText is null)
            {
                state.FirstUserText = UserText(root, type);
            }
        }
    }

    // tail read: everything that moves the live state
    public static void Apply(CodexRolloutState state, ReadOnlySpan<byte> line)
    {
        if (!TryParse(line, out var doc))
        {
            return;
        }

        using (doc)
        {
            var root = doc.RootElement;
            var stamp = CodexJson.Time(root, "timestamp");
            if (stamp is { } at)
            {
                state.LineSeconds.Enqueue(at.ToUnixTimeSeconds());
            }

            var type = CodexJson.String(root, "type");
            if (!CodexJson.TryObject(root, "payload", out var payload))
            {
                return;
            }

            var kind = CodexJson.String(payload, "type");
            switch (type)
            {
                case TYPE_TURN_CONTEXT:
                    state.Model = CodexJson.String(payload, "model") ?? state.Model;
                    break;
                case TYPE_EVENT:
                    ApplyEvent(state, payload, kind, stamp);
                    break;
                case TYPE_RESPONSE:
                    ApplyResponse(state, payload, kind, stamp);
                    break;
            }

            state.FirstUserText ??= UserText(root, type);
        }
    }

    static void ApplyEvent(CodexRolloutState state, JsonElement payload, string? kind, DateTimeOffset? stamp)
    {
        switch (kind)
        {
            case EVENT_TASK_STARTED:
                state.TurnActive = true;
                state.StateSince = stamp ?? state.StateSince;
                state.ContextWindow = CodexJson.Long(payload, "model_context_window") ?? state.ContextWindow;
                break;
            case EVENT_TASK_COMPLETE:
                EndTurn(state, stamp, CodexActivityText.Snippet(CodexJson.String(payload, "last_agent_message")));
                break;
            case EVENT_TURN_ABORTED:
                EndTurn(state, stamp, null);
                break;
            case EVENT_TOKEN_COUNT:
                ApplyTokens(state, payload);
                break;
            case EVENT_AGENT_MESSAGE:
                SetActivity(state, CodexActivityText.Snippet(CodexJson.String(payload, "message")), stamp);
                break;
        }
    }

    static void EndTurn(CodexRolloutState state, DateTimeOffset? stamp, string? lastMessage)
    {
        state.TurnActive = false;
        state.StateSince = stamp ?? state.StateSince;
        state.Activity = string.IsNullOrEmpty(lastMessage) ? null : lastMessage;
        AddToTrail(state, lastMessage, stamp);
    }

    static void ApplyTokens(CodexRolloutState state, JsonElement payload)
    {
        // info is null on rate-limit-only updates
        if (!CodexJson.TryObject(payload, "info", out var info))
        {
            return;
        }

        var used = CodexJson.TryObject(info, "last_token_usage", out var last) ? CodexJson.Long(last, "total_tokens") : null;
        used ??= CodexJson.TryObject(info, "total_token_usage", out var total) ? CodexJson.Long(total, "total_tokens") : null;
        state.ContextTokens = used ?? state.ContextTokens;
        state.ContextWindow = CodexJson.Long(info, "model_context_window") ?? state.ContextWindow;
    }

    static void ApplyResponse(CodexRolloutState state, JsonElement payload, string? kind, DateTimeOffset? stamp)
    {
        switch (kind)
        {
            case ITEM_FUNCTION_CALL:
                SetActivity(state, CodexActivityText.FunctionCall(
                    CodexJson.String(payload, "name") ?? "tool",
                    CodexJson.String(payload, "arguments")), stamp);
                break;
            case ITEM_CUSTOM_CALL:
                SetActivity(state, CodexActivityText.CustomCall(
                    CodexJson.String(payload, "name") ?? "tool",
                    CodexJson.String(payload, "input")), stamp);
                break;
            case ITEM_MESSAGE when CodexJson.String(payload, "role") == ROLE_ASSISTANT:
                SetActivity(state, CodexActivityText.Snippet(MessageText(payload)), stamp);
                break;
        }
    }

    static void SetActivity(CodexRolloutState state, string text, DateTimeOffset? stamp)
    {
        if (text.Length > 0)
        {
            state.Activity = text;
            AddToTrail(state, text, stamp);
        }
    }

    // a line with no timestamp can't be placed, so it is left out. codex writes a reply as an event, a response
    // item and the turn's last message: the trail folds the repeats into one step
    static void AddToTrail(CodexRolloutState state, string? text, DateTimeOffset? stamp)
    {
        if (stamp is { } at)
        {
            state.Trail.Add(at, text);
        }
    }

    static void ReadMeta(CodexRolloutState state, JsonElement root, JsonElement payload)
    {
        state.Id = CodexJson.String(payload, "id");
        state.ParentId = CodexJson.String(payload, "parent_thread_id");
        state.AgentNickname = CodexJson.String(payload, "agent_nickname");
        state.AgentRole = CodexJson.String(payload, "agent_role");
        state.Cwd = CodexJson.String(payload, "cwd") ?? "";
        state.Originator = CodexJson.String(payload, "originator");
        state.StartedAt = CodexJson.Time(payload, "timestamp") ?? CodexJson.Time(root, "timestamp");
        state.Branch = CodexJson.TryObject(payload, "git", out var git) ? CodexJson.String(git, "branch") : null;
    }

    // the real prompt, from either the response item or the older event shape
    static string? UserText(JsonElement root, string? type)
    {
        if (!CodexJson.TryObject(root, "payload", out var payload))
        {
            return null;
        }

        string? text = null;
        if (type == TYPE_EVENT && CodexJson.String(payload, "type") == EVENT_USER_MESSAGE)
        {
            text = CodexJson.String(payload, "message");
        }
        else if (type == TYPE_RESPONSE && CodexJson.String(payload, "type") == ITEM_MESSAGE
            && CodexJson.String(payload, "role") == ROLE_USER)
        {
            text = MessageText(payload, skipInjected: true);
        }

        return string.IsNullOrWhiteSpace(text) || IsInjected(text) ? null : text.Trim();
    }

    // first text part of a message's content array
    static string? MessageText(JsonElement payload, bool skipInjected = false)
    {
        if (!payload.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var part in content.EnumerateArray())
        {
            var text = CodexJson.String(part, "text");
            if (!string.IsNullOrWhiteSpace(text) && !(skipInjected && IsInjected(text)))
            {
                return text;
            }
        }

        return null;
    }

    static bool IsInjected(string text)
    {
        var trimmed = text.AsSpan().TrimStart();
        foreach (var prefix in INJECTED_PREFIXES)
        {
            if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    static bool TryParse(ReadOnlySpan<byte> line, out JsonDocument doc)
    {
        doc = null!;
        try
        {
            var reader = new Utf8JsonReader(line);
            if (!JsonDocument.TryParseValue(ref reader, out var parsed) || parsed is null)
            {
                return false;
            }

            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                parsed.Dispose();
                return false;
            }

            doc = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
