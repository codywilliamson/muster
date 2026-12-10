using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Muster.E2E.Harness;

// `muster serve` on a free port, started and stopped like a person would: wait for the url, ctrl+c to stop
public sealed class RunningServer : IAsyncDisposable
{
    const string LISTENING = "listening ";
    readonly Process _process;
    readonly Task<string> _stderr;

    RunningServer(Process process, Uri url)
    {
        _process = process;
        _stderr = process.StandardError.ReadToEndAsync();
        Url = url;
    }

    public Uri Url { get; }

    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public static async Task<RunningServer> StartAsync(FakeHome home, int port)
    {
        var process = Process.Start(MusterProcess.StartInfo(["serve", "--port", port.ToString(), "--plain"], environment: home.Environment))!;
        using var cts = new CancellationTokenSource(MusterProcess.Timeout);
        var line = await process.StandardOutput.ReadLineAsync(cts.Token)
            ?? throw new InvalidOperationException($"serve exited before printing its url: {await process.StandardError.ReadToEndAsync()}");
        if (!line.StartsWith(LISTENING, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"unexpected first line: {line}");
        }
        return new RunningServer(process, new Uri(line[LISTENING.Length..]));
    }

    // sigint where the os has one, a kill on windows where a child can't be sent ctrl+c without sharing our console
    public async Task<int> StopAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            _process.Kill(entireProcessTree: true);
        }
        else
        {
            using var kill = Process.Start("kill", ["-INT", _process.Id.ToString()])!;
            await kill.WaitForExitAsync();
        }

        using var cts = new CancellationTokenSource(MusterProcess.Timeout);
        await _process.WaitForExitAsync(cts.Token);
        await _stderr;
        return _process.ExitCode;
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }
        _process.Dispose();
    }
}
