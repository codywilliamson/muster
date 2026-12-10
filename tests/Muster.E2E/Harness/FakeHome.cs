namespace Muster.E2E.Harness;

// an empty home with an empty dir per agent, so the exe never reads the real agent dirs of whoever runs the suite
public sealed class FakeHome : IDisposable
{
    static readonly (string Variable, string Dir)[] AgentDirs =
    [
        ("MUSTER_CLAUDE_DIR", ".claude"),
        ("MUSTER_CODEX_DIR", ".codex"),
        ("MUSTER_ANTIGRAVITY_DIR", "antigravity"),
        ("MUSTER_OPENCODE_DIR", "opencode"),
        ("MUSTER_CURSOR_DIR", ".cursor"),
        ("MUSTER_CURSOR_APP_DIR", "cursor-app"),
        ("MUSTER_GROK_DIR", ".grok"),
    ];

    FakeHome(string root) => Root = root;

    public string Root { get; }

    public Dictionary<string, string> Environment { get; } = [];

    public static FakeHome Create()
    {
        var home = new FakeHome(Path.Combine(Path.GetTempPath(), "muster-e2e-" + Guid.NewGuid().ToString("N")));
        foreach (var (variable, dir) in AgentDirs)
        {
            var path = Path.Combine(home.Root, dir);
            Directory.CreateDirectory(path);
            home.Environment[variable] = path;
        }

        home.Environment["HOME"] = home.Root;
        home.Environment["USERPROFILE"] = home.Root;
        return home;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
