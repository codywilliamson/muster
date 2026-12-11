namespace Muster.E2E.Harness;

// a synthetic transcript for the ClaudeRegistry session: one Bash tool call per second, ending now
public static class ClaudeTranscript
{
    const string PROJECT_FOLDER = "-work-demo-app";

    public static string Command(int call) => $"step {call}";

    public static void Write(FakeHome home, int calls)
    {
        var folder = Path.Combine(home.Environment["MUSTER_CLAUDE_DIR"], "projects", PROJECT_FOLDER);
        Directory.CreateDirectory(folder);
        var start = DateTimeOffset.UtcNow.AddSeconds(-calls);
        var lines = Enumerable.Range(1, calls).Select(call => Line(call, start.AddSeconds(call)));
        File.WriteAllLines(Path.Combine(folder, ClaudeRegistry.SESSION_ID + ".jsonl"), lines);
    }

    static string Line(int call, DateTimeOffset at) =>
        $$$"""{"type":"assistant","isSidechain":false,"timestamp":"{{{at.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'}}}","message":{"model":"model-x","role":"assistant","content":[{"type":"tool_use","id":"tool-{{{call}}}","name":"Bash","input":{"command":"{{{Command(call)}}}"}}]}}""";
}
