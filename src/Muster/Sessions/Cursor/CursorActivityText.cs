using System.Text.Json;

namespace Muster.Sessions.Cursor;

// turns a bubble value into the one-line Activity: "run_terminal_cmd: dotnet test", "read_file: Parser.cs", or reply text
static class CursorActivityText
{
    // rawArgs keys, from cursor's own tool calls
    static readonly string[] PATH_KEYS = ["target_file", "file_path", "relative_workspace_path", "target_directory"];
    static readonly string[] TEXT_KEYS = ["command", "pattern", "query", "search_term", "glob_pattern"];

    public static string? FromBubble(string? json)
    {
        using var document = CursorJson.Parse(json);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        if (CursorJson.String(root, "toolFormerData", "name") is { Length: > 0 } tool)
        {
            return ToolCall(tool, CursorJson.String(root, "toolFormerData", "rawArgs"));
        }

        return CursorJson.String(root, "text") is { } text && !string.IsNullOrWhiteSpace(text) ? Fit(text) : null;
    }

    static string ToolCall(string tool, string? rawArgs)
    {
        using var args = CursorJson.Parse(rawArgs);
        var detail = args is null ? null : Detail(args.RootElement);
        return string.IsNullOrWhiteSpace(detail) ? Fit(tool) : Fit($"{tool}: {detail}");
    }

    static string? Detail(JsonElement args)
    {
        foreach (var key in PATH_KEYS)
        {
            if (CursorJson.String(args, key) is { Length: > 0 } path)
            {
                return FileName(path);
            }
        }

        foreach (var key in TEXT_KEYS)
        {
            if (CursorJson.String(args, key) is { Length: > 0 } text)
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
