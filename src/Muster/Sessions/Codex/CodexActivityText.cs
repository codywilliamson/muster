using System.Text.Json;
using System.Text.RegularExpressions;

namespace Muster.Sessions.Codex;

// turns a tool call or a message into the one-line Activity string
static partial class CodexActivityText
{
    const string PATCH_MARKER = "*** ";
    const string PATCH_BEGIN = "*** Begin Patch";
    static readonly string[] ARGUMENT_KEYS = ["cmd", "command", "path", "file_path", "query", "url", "task_name", "target"];

    [GeneratedRegex("""\bcmd\s*:\s*"((?:[^"\x5C]|\x5C.)*)""")]
    private static partial Regex ExecCommand();

    public static string Snippet(string? text) => Fit(text ?? "");

    // function_call: arguments is a json string
    public static string FunctionCall(string name, string? arguments) =>
        Join(name, DetailFromArguments(arguments));

    // custom_tool_call: input is free text (js for exec, a patch for apply_patch)
    public static string CustomCall(string name, string? input) =>
        Join(name, DetailFromInput(input));

    static string Join(string name, string? detail) =>
        string.IsNullOrWhiteSpace(detail) ? Fit(name) : Fit($"{name}: {detail}");

    static string? DetailFromArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(arguments);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var key in ARGUMENT_KEYS)
            {
                if (doc.RootElement.TryGetProperty(key, out var value) && ValueText(value) is { Length: > 0 } text)
                {
                    return text;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string? ValueText(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var parts = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                parts.Add(item.GetString() ?? "");
            }
        }

        // ["pwsh", "-Command", "dotnet test"] reads best as just the script
        return parts.Count >= 3 && parts[1].StartsWith('-') ? parts[^1] : string.Join(' ', parts);
    }

    static string? DetailFromInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var exec = ExecCommand().Match(input);
        if (exec.Success)
        {
            return exec.Groups[1].Value.Replace("\\\"", "\"").Replace("\\n", " ").Replace("\\\\", "\\");
        }

        foreach (var raw in input.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line == PATCH_BEGIN)
            {
                continue;
            }

            return line.StartsWith(PATCH_MARKER, StringComparison.Ordinal) ? line[PATCH_MARKER.Length..] : line;
        }

        return null;
    }

    static string Fit(string text) => DisplayText.Clean(text, SessionSnapshot.ACTIVITY_MAX_LENGTH);
}
