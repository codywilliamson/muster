namespace Muster.Sessions.Claude;

// turns a tool call into the one-line "Bash: dotnet test" shown on the dashboard
public static class ToolActivity
{
    // most telling input field first. description sits after the fields it only describes
    public static readonly string[] INPUT_KEYS =
    [
        "command", "file_path", "notebook_path", "pattern", "path", "query", "url", "description", "prompt", "skill",
    ];

    // an Agent/Task call's description names the subagent
    public static readonly int DESCRIPTION_INDEX = Array.IndexOf(INPUT_KEYS, "description");

    static readonly HashSet<string> PathKeys = ["file_path", "notebook_path", "path"];
    static readonly HashSet<string> SubagentTools = ["Agent", "Task"];

    public static bool StartsSubagent(string? toolName) => toolName is not null && SubagentTools.Contains(toolName);

    // values lines up with INPUT_KEYS, null where the input had no such string field
    public static string Format(string name, string?[] values)
    {
        for (var i = 0; i < INPUT_KEYS.Length; i++)
        {
            var value = values[i];
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            var shown = PathKeys.Contains(INPUT_KEYS[i]) ? FileName(value) : value;
            return DisplayText.Clean($"{name}: {shown}", SessionSnapshot.ACTIVITY_MAX_LENGTH);
        }

        return DisplayText.Clean(name, SessionSnapshot.ACTIVITY_MAX_LENGTH);
    }

    static string FileName(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }
}
