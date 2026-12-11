namespace Muster.E2E.Harness;

// one synthetic claude registry file in a fake home. the pid is this test process, so muster sees a live session
public static class ClaudeRegistry
{
    public const string SESSION_ID = "33333333-aaaa-bbbb-cccc-000000000003";
    public const string BUSY = "busy";
    public const string WAITING = "waiting";
    public const string IDLE = "idle";

    // written to a temp name and moved into place, the way an agent swaps a state file, so muster never reads half of it
    public static void Write(FakeHome home, string status)
    {
        var pid = Environment.ProcessId;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var sessions = Path.Combine(home.Environment["MUSTER_CLAUDE_DIR"], "sessions");
        Directory.CreateDirectory(sessions);
        var staged = Path.Combine(home.Root, $"{pid}.json.tmp");
        File.WriteAllText(staged,
            $$"""{"pid":{{pid}},"sessionId":"{{SESSION_ID}}","cwd":"/work/demo-app","startedAt":{{now}},"kind":"interactive","entrypoint":"cli","status":"{{status}}","updatedAt":{{now}},"statusUpdatedAt":{{now}}}""");
        File.Move(staged, Path.Combine(sessions, $"{pid}.json"), overwrite: true);
    }
}
