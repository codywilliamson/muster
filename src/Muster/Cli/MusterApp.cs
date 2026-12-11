using System.Runtime.InteropServices;
using System.Text.Json;
using System.Globalization;
using Muster.Features.Doctor;
using Muster.Features.List;
using Muster.Features.Serve;
using Muster.Features.Update;
using Muster.Features.Wait;
using Muster.Shared;
using Muster.Shared.Json;
using Muster.Shared.Output;
using XenoAtom.CommandLine;

namespace Muster.Cli;

// one option or positional, added through the matching Command.Add overload
sealed record Opt(string Prototype, string Description, Action<string?>? OnValue = null, List<string>? Values = null)
{
    public Opt(string prototype, string description, List<string> values) : this(prototype, description, null, values) { }

    public void AddTo(Command command)
    {
        if (Values is not null)
        {
            command.Add(Prototype, Description, Values);
        }
        else
        {
            command.Add(Prototype, Description, OnValue!);
        }
    }
}

// options every command accepts
sealed class CommonArgs
{
    public bool Plain { get; set; }

    public bool Json { get; set; }

    public bool Agent { get; set; }

    public bool Verbose { get; set; }
}

public sealed class MusterApp(CliEnvironment env, CancellationToken ct)
{
    const string BLANK_LINE = "";
    const string SERVE = "serve";
    const int MAX_PORT = 65535;
    // flags that make sense with no command, so `muster --open` serves like `muster serve --open`
    static readonly string[] ServeFlags = ["--port", "--host", "--allow-host", "--open"];
    ExitCode? _result;

    public async Task<ExitCode> RunAsync(string[] args)
    {
        args = WithDefaultCommand(args);
        var app = new CommandApp(AppInfo.NAME)
        {
            new CommandUsage("Usage: {NAME} <command> [options]"),
            BLANK_LINE,
            "Live dashboard of your Claude Code, Codex, Antigravity, opencode, Cursor and Grok Build sessions. No command runs serve.",
            BLANK_LINE,
            new HelpOption(),
            new VersionOption($"{env.Version} ({RuntimeInformation.RuntimeIdentifier})"),
            BLANK_LINE,
            Serve(),
            List(),
            Wait(),
            Doctor(),
            Update(),
            Skill(),
        };
        app.Add(Help(app));
        app.Add(BLANK_LINE);
        foreach (var line in HelpText.RootExamples)
        {
            app.Add(line);
        }

        var parserExit = await app.RunAsync(args);
        // the parser reports bad args as 1, which is our "failed"; commands always set _result
        return _result ?? (parserExit == 0 ? ExitCode.Success : ExitCode.Usage);
    }

    Command Serve()
    {
        string? port = null;
        string? host = null;
        var open = false;
        var allowHosts = new List<string>();
        return Define(SERVE, "Start the dashboard and print its url (the default command)",
            [
                new Opt("port=", $"Port to listen on (default {ServeOptions.DEFAULT_PORT})", v => port = v),
                new Opt("host=", $"Address to bind (default {ServeOptions.DEFAULT_HOST}). The dashboard has no auth", v => host = v),
                new Opt("allow-host=", "Also answer requests for this host name, e.g. a tailnet name (repeatable)", v => allowHosts.Add(v ?? "")),
                new Opt("open", "Open the dashboard in the default browser", _ => open = true),
            ],
            (run, token) => new ServeCommand(run).RunAsync(new ServeOptions(ParsePort(port), host ?? ServeOptions.DEFAULT_HOST, open, allowHosts), token));
    }

    Command List() => Define("ls", "Print the live sessions once",
        [],
        (run, token) => new ListCommand(run).RunAsync(new ListOptions(), token),
        json: true);

    Command Wait()
    {
        string? target = null;
        string? session = null;
        string? timeout = null;
        return Define("wait", "Block until a session needs you or finishes its turn, then print it",
            [
                new Opt("for=", $"What to wait for: {WaitTargets.NEEDS_YOU} (default), {WaitTargets.DONE} or {WaitTargets.ANY}", v => target = v),
                new Opt("session=", "Only sessions whose id starts with this", v => session = v),
                new Opt("timeout=", $"Give up after this long, like 30s, 10m or 2h (exit {(int)ExitCode.TimedOut})", v => timeout = v),
            ],
            (run, token) => new WaitCommand(run).RunAsync(new WaitOptions(WaitTargets.Parse(target), SessionPrefix(session), WaitTimeout.Parse(timeout)), token),
            json: true);
    }

    // an empty prefix would match every session, which is what an unset shell variable gives
    static string? SessionPrefix(string? text) => text is { Length: 0 }
        ? throw MusterException.Usage("--session needs an id prefix", $"try: {AppInfo.NAME} ls --json")
        : text;

    Command Doctor() => Define("doctor", "Check which agent directories muster can read and what it finds",
        [],
        (run, token) => new DoctorCommand(run).RunAsync(new DoctorOptions(), token),
        json: true);

    Command Update()
    {
        var check = false;
        var yes = false;
        var force = false;
        return Define("update", "Replace this muster with the latest release (the only command that uses the network)",
            [
                new Opt("check", "Only report the current and latest version, download nothing", _ => check = true),
                new Opt("yes", "Skip the confirmation question", _ => yes = true),
                new Opt("force", "Update a dev build (version 0.0.0)", _ => force = true),
            ],
            (run, token) => new UpdateCommand(run).RunAsync(new UpdateOptions(check, yes, force), token),
            json: true);
    }

    Command Skill() => Define("skill", "Print the agent skill (SKILL.md) to stdout",
        [],
        (_, token) => new SkillCommand().RunAsync(new SkillOptions(), token));

    // long help: examples first, then the command's own --help
    Command Help(CommandApp app)
    {
        var target = new List<string>();
        return new Command("help", "Long help for a command, same as <command> --help")
        {
            new HelpOption(),
            { "<command>?", "Command name", target },
            (ctx, _) =>
            {
                _result = ExitCode.Success;
                if (target.Count == 0)
                {
                    app.ShowHelp(ctx.RunConfig);
                    return ValueTask.FromResult((int)_result);
                }

                var command = app.OfType<Command>().FirstOrDefault(c => c.Name == target[0]);
                if (command is null)
                {
                    ctx.Error.WriteLine($"{AppInfo.NAME} help: unknown command '{target[0]}'");
                    ctx.Error.WriteLine($"  try: {AppInfo.NAME} --help");
                    _result = ExitCode.Usage;
                    return ValueTask.FromResult((int)_result);
                }

                command.ShowHelp(ctx.RunConfig);
                return ValueTask.FromResult((int)_result);
            },
        };
    }

    Command Define(string name, string description, IEnumerable<Opt> options, Func<RunContext, CancellationToken, Task<ExitCode>> action, bool json = false)
    {
        var common = new CommonArgs();
        var command = new Command(name, description) { new HelpOption() };
        foreach (var option in options)
        {
            option.AddTo(command);
        }

        if (json)
        {
            new Opt("json", "JSON on stdout, one object per line", _ => common.Json = true).AddTo(command);
        }

        new Opt("agent", "Agent output: plain, never prompts, summary line on stderr", _ => common.Agent = true).AddTo(command);
        new Opt("plain", "Plain output even on a terminal", _ => common.Plain = true).AddTo(command);
        new Opt("verbose", "More detail on stderr", _ => common.Verbose = true).AddTo(command);
        foreach (var line in HelpText.CommandHelp(name))
        {
            command.Add(line);
        }

        command.Add(async (_, _) =>
        {
            _result = await Execute(name, common, action);
            return (int)_result;
        });
        return command;
    }

    // the single error boundary: expected failures print message plus hint, a stack trace means a bug
    async Task<ExitCode> Execute(string name, CommonArgs common, Func<RunContext, CancellationToken, Task<ExitCode>> action)
    {
        var mode = OutputModes.Detect(common.Json, common.Plain, common.Agent, env);
        var reporter = OutputModes.Create(mode, common.Verbose, env);
        var run = new RunContext(name, env, mode, reporter);
        try
        {
            var exitCode = await action(run, ct);
            WriteAgentFooter(run);
            return exitCode;
        }
        catch (MusterException e)
        {
            WriteError(mode, reporter, e.Message, e.Hint, e.ExitCode);
            return e.ExitCode;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            WriteError(mode, reporter, "cancelled", null, ExitCode.Aborted);
            return ExitCode.Aborted;
        }
    }

    // one line an agent can read last: `ls: 3 sessions, 1 need you, 12ms`
    static void WriteAgentFooter(RunContext run)
    {
        if (run.Mode == OutputMode.Agent && run.Summary is { } summary)
        {
            Console.Error.WriteLine($"{run.Command}: {summary}, {Durations.Format(run.Elapsed)}");
        }
    }

    static void WriteError(OutputMode mode, IReporter reporter, string message, string? hint, ExitCode exitCode)
    {
        if (mode == OutputMode.Json)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new ErrorLine(message, hint, (int)exitCode), MusterJson.Readable.ErrorLine));
            return;
        }

        reporter.Error($"{AppInfo.NAME}: {message}", hint);
    }

    static string[] WithDefaultCommand(string[] args)
    {
        if (args.Length == 0 || Array.Exists(ServeFlags, flag => args[0] == flag || args[0].StartsWith(flag + "=", StringComparison.Ordinal)))
        {
            return [SERVE, .. args];
        }
        return args;
    }

    static int ParsePort(string? text)
    {
        if (text is null)
        {
            return ServeOptions.DEFAULT_PORT;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > MAX_PORT)
        {
            throw MusterException.Usage($"invalid port '{text}'", $"try: {AppInfo.NAME} serve --port {ServeOptions.DEFAULT_PORT}");
        }
        return port;
    }
}
