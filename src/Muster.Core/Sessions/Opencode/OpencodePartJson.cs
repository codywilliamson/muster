namespace Muster.Sessions.Opencode;

// reads the data column of a part row
static class OpencodePartJson
{
    const string TOOL_TYPE = "tool";
    const string TEXT_TYPE = "text";

    public static OpencodePart Parse(long updatedMs, string data)
    {
        using var doc = OpencodeJson.Parse(data);
        if (doc is null)
        {
            return new OpencodePart(OpencodePartKind.Other, null, null, null, updatedMs);
        }

        var root = doc.RootElement;
        switch (OpencodeJson.String(root, "type"))
        {
            case TOOL_TYPE:
                var tool = OpencodeJson.String(root, "tool");
                var input = OpencodeJson.Path(root, "state", "input");
                return new OpencodePart(
                    OpencodePartKind.Tool, tool, OpencodeJson.String(root, "state", "status"),
                    tool is null ? null : OpencodeActivityText.ToolCall(tool, input), updatedMs);
            case TEXT_TYPE:
                var text = OpencodeActivityText.Snippet(OpencodeJson.String(root, "text"));
                return new OpencodePart(OpencodePartKind.Text, null, null, text.Length == 0 ? null : text, updatedMs);
            default:
                return new OpencodePart(OpencodePartKind.Other, null, null, null, updatedMs);
        }
    }
}
