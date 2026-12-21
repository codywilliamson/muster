using System.Text.Json;

namespace Muster.Sessions.Opencode;

// turns a tool part or reply text into the one-line Activity string
static class OpencodeActivityText
{
    static readonly string[] PATH_KEYS = ["filePath", "path"];
    static readonly string[] TEXT_KEYS = ["command", "pattern", "query", "url", "description", "prompt"];

    public static string Snippet(string? text) => Fit(text ?? "");

    // "bash: pnpm test", "edit: sender.ts"
    public static string ToolCall(string tool, JsonElement? input)
    {
        var detail = input is { ValueKind: JsonValueKind.Object } args ? Detail(args) : null;
        return string.IsNullOrWhiteSpace(detail) ? Fit(tool) : Fit($"{tool}: {detail}");
    }

    static string? Detail(JsonElement args)
    {
        foreach (var key in PATH_KEYS)
        {
            if (OpencodeJson.String(args, key) is { Length: > 0 } path)
            {
                return FileName(path);
            }
        }

        foreach (var key in TEXT_KEYS)
        {
            if (OpencodeJson.String(args, key) is { Length: > 0 } text)
            {
                return text;
            }
        }

        return null;
    }

    static string FileName(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        return trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    static string Fit(string text) => DisplayText.Clean(text, SessionSnapshot.ACTIVITY_MAX_LENGTH);
}
