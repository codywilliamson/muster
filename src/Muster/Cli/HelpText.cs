namespace Muster.Cli;

// copy-pasteable examples for agents, kept apart from the wiring
static class HelpText
{
    const string EXIT_CODES = "Exit codes: 0 ok, 1 failed, 2 usage, 3 cancelled, 4 declined, 5 timed out";

    public static readonly string[] RootExamples =
    [
        "Examples:",
        "  muster --open                  dashboard at http://127.0.0.1:4590/, opened in the browser",
        "  muster ls                      the live sessions as a table",
        "  muster ls --json               the roster once, as json",
        "  muster wait --timeout 10m      block until a session needs you, then print it",
        "  muster update                  replace this muster with the latest release",
        "  muster skill > ~/.claude/skills/muster/SKILL.md",
        "",
        EXIT_CODES,
        "More: muster help <command>",
    ];

    static readonly Dictionary<string, string[]> CommandExamples = new()
    {
        ["serve"] =
        [
            "muster serve                   dashboard on 127.0.0.1:4590",
            "muster serve --port 5000 --open",
            "muster serve --host 0.0.0.0    reachable from your lan, no auth",
            "muster serve --host 0.0.0.0 --allow-host mybox.example.ts.net",
        ],
        ["ls"] =
        [
            "muster ls                      table: state, project, branch, agent, age, activity",
            "muster ls --json               one object, same shape as /api/roster",
        ],
        ["wait"] =
        [
            "muster wait                    block until a session needs you, then print it",
            "muster wait --for done --session 0b1c --timeout 30m",
            "muster wait --for any --json   one object with the reason and the session",
        ],
        ["doctor"] = ["muster doctor                  which agent dirs were found and what one scan sees",
            "muster doctor --json           one json line per check, then a done line"],
        ["update"] =
        [
            "muster update --check          current and latest version, no download",
            "muster update                  ask, then replace this install with the latest release",
            "muster update --yes --json     no question, one json object with the result",
        ],
        ["skill"] = ["muster skill > ~/.claude/skills/muster/SKILL.md"],
        ["help"] = ["muster help serve"],
    };

    // appended under a command's flags, so `muster ls --help` ends with things to paste
    public static IEnumerable<string> CommandHelp(string command)
    {
        if (!CommandExamples.TryGetValue(command, out var lines))
        {
            yield break;
        }

        yield return "";
        yield return "Examples:";
        foreach (var line in lines)
        {
            yield return $"  {line}";
        }

        yield return "";
        yield return EXIT_CODES;
    }
}
