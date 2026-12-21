using System.Net;
using Muster.Shared;
using Muster.Shared.Output;
using XenoAtom.Terminal;

namespace Muster.Features.Serve;

public sealed record ServeOptions(int Port, string Host, bool Open, IReadOnlyList<string> AllowHosts)
{
    public const int DEFAULT_PORT = 4590;
    public const string DEFAULT_HOST = "127.0.0.1";
}

// runs the dashboard until ctrl+c. stopping is the normal end, so it exits 0
public sealed class ServeCommand(RunContext run)
{
    const string LOCALHOST = "localhost";

    public async Task<ExitCode> RunAsync(ServeOptions options, CancellationToken ct)
    {
        var address = ParseHost(options.Host);
        foreach (var name in options.AllowHosts)
        {
            CheckAllowedHost(name);
        }

        if (!IPAddress.IsLoopback(address))
        {
            run.Reporter.Warn($"listening on {options.Host}: the dashboard has no auth, anyone who can reach this address can see your sessions, their folder paths and the commands your agents run");
        }

        var roster = CliMachineRoster.Create(run.Env);
        roster.Poll();
        await using var server = await DashboardServer.StartAsync(roster, address, options.Port, HostGuard.For(run.Env.MachineName, options.AllowHosts), run.Env.Clock, ct, run);
        PrintUrl(server.Url);
        if (!server.DashboardBuilt)
        {
            run.Reporter.Info("this build has no dashboard page, /api/roster and /api/events still work");
        }

        if (options.Open && !BrowserLauncher.TryOpen(server.Url))
        {
            run.Reporter.Warn($"could not open a browser, open {server.Url} yourself");
        }

        await roster.RunAsync(ct);
        run.Summary = "stopped";
        return ExitCode.Success;
    }

    void PrintUrl(Uri url)
    {
        if (run.Mode != OutputMode.Pretty)
        {
            Console.Out.WriteLine($"listening {url}");
            return;
        }

        Terminal.WriteMarkup("[bold]muster[/]  ");
        Terminal.BeginLink(url.AbsoluteUri);
        Terminal.WriteMarkup("[cyan]" + MarkupText.Escape(url.AbsoluteUri) + "[/]");
        Terminal.EndLink();
        Terminal.WriteMarkupLine("  [dim]ctrl+c to stop[/]");
    }

    // a dns name as a browser would send it in Host, no port or scheme
    static void CheckAllowedHost(string name)
    {
        if (Uri.CheckHostName(name) != UriHostNameType.Dns)
        {
            throw MusterException.Usage($"--allow-host '{name}' is not a host name", $"try: {AppInfo.NAME} serve --allow-host mybox.example.ts.net");
        }
    }

    static IPAddress ParseHost(string host)
    {
        if (string.Equals(host, LOCALHOST, StringComparison.OrdinalIgnoreCase))
        {
            return IPAddress.Loopback;
        }

        if (IPAddress.TryParse(host, out var address))
        {
            return address;
        }

        throw MusterException.Usage($"host '{host}' is not an ip address", $"try: {AppInfo.NAME} serve --host {ServeOptions.DEFAULT_HOST}");
    }
}
