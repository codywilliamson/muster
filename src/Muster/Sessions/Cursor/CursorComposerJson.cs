namespace Muster.Sessions.Cursor;

// the parts of a composerData:<id> value the snapshot needs. the conversation itself lives in bubbleId:<id>:<bubble> keys
static class CursorComposerJson
{
    public const string GENERATING = "generating";

    // LastBubbleIds are the newest ActivityTrail.MAX_STEPS bubbles, oldest first
    public sealed record Parsed(
        string? Status, bool Blocking, string? Model, long? ContextTokens, long? ContextWindow, int BubbleCount, IReadOnlyList<string> LastBubbleIds);

    public static Parsed? Parse(string? json)
    {
        using var document = CursorJson.Parse(json);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        var bubbles = CursorJson.Path(root, "fullConversationHeadersOnly");
        var count = bubbles is { ValueKind: System.Text.Json.JsonValueKind.Array } list ? list.GetArrayLength() : 0;
        var last = new List<string>(ActivityTrail.MAX_STEPS);
        for (var i = Math.Max(0, count - ActivityTrail.MAX_STEPS); i < count; i++)
        {
            if (CursorJson.String(bubbles!.Value[i], "bubbleId") is { Length: > 0 } id)
            {
                last.Add(id);
            }
        }

        var window = CursorJson.Long(root, "contextTokenLimit");
        return new Parsed(
            Status: CursorJson.String(root, "status"),
            Blocking: CursorJson.True(root, "hasBlockingPendingActions"),
            Model: CursorJson.String(root, "modelConfig", "modelName") is { Length: > 0 } model ? model : null,
            ContextTokens: CursorJson.Long(root, "contextTokensUsed"),
            ContextWindow: window > 0 ? window : null,
            BubbleCount: count,
            LastBubbleIds: last);
    }
}
