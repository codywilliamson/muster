using System.Text.Json;

namespace Muster.Sessions.Grok;

// turns a tool call or a message into the one-line Activity string
static class GrokActivityText
{
    // the argument that best says what a grok build tool is doing, first match wins
    static readonly string[] ARGUMENT_KEYS =
        ["command", "target_file", "file_path", "pattern", "path", "query", "url", "target_directory", "description"];

    public static string Snippet(string? text) => Fit(text ?? "");

    // tool_call: title is the tool name, rawInput the arguments object
    public static string ToolCall(string name, JsonElement rawInput)
    {
        var detail = Detail(rawInput);
        return string.IsNullOrWhiteSpace(detail) ? Fit(name) : Fit($"{name}: {detail}");
    }

    static string? Detail(JsonElement rawInput)
    {
        foreach (var key in ARGUMENT_KEYS)
        {
            if (GrokJson.String(rawInput, key) is { Length: > 0 } text)
            {
                return text;
            }
        }

        return null;
    }

    static string Fit(string text) => DisplayText.Clean(text, SessionSnapshot.ACTIVITY_MAX_LENGTH);
}
