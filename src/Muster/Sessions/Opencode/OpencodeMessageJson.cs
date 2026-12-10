namespace Muster.Sessions.Opencode;

// reads the data column of a message row
static class OpencodeMessageJson
{
    public static OpencodeMessage? Parse(string id, long createdMs, long updatedMs, string data)
    {
        using var doc = OpencodeJson.Parse(data);
        if (doc is null)
        {
            return null;
        }

        var root = doc.RootElement;
        var role = OpencodeJson.String(root, "role");
        if (role is null)
        {
            return null;
        }

        // assistant rows carry modelID flat, user rows nest it under model
        var model = OpencodeJson.String(root, "modelID") ?? OpencodeJson.String(root, "model", "modelID");
        return new OpencodeMessage(id, role, createdMs, updatedMs, OpencodeJson.Long(root, "time", "completed"), model, ContextTokens(root));
    }

    // input + cache read + cache write; null when the message has no usage yet
    static long? ContextTokens(System.Text.Json.JsonElement root)
    {
        if (OpencodeJson.Path(root, "tokens") is not { ValueKind: System.Text.Json.JsonValueKind.Object })
        {
            return null;
        }

        var total = (OpencodeJson.Long(root, "tokens", "input") ?? 0)
            + (OpencodeJson.Long(root, "tokens", "cache", "read") ?? 0)
            + (OpencodeJson.Long(root, "tokens", "cache", "write") ?? 0);
        return total > 0 ? total : null;
    }
}
