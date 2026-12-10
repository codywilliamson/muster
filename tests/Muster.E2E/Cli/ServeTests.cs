using System.Text.Json;
using Muster.E2E.Harness;

namespace Muster.E2E.Cli;

// the published exe as a server: url on stdout, the api answers, the event stream starts with the roster
public class ServeTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    [Test]
    public async Task Serve_answers_health_roster_and_events_then_stops()
    {
        using var home = FakeHome.Create();
        await using var server = await RunningServer.StartAsync(home, RunningServer.FreePort());
        using var http = new HttpClient { BaseAddress = server.Url, Timeout = Patience };
        using var cts = new CancellationTokenSource(Patience);

        var health = await http.GetStringAsync("/healthz", cts.Token);
        var roster = JsonDocument.Parse(await http.GetStringAsync("/api/roster", cts.Token)).RootElement;
        var firstEvent = await FirstEventAsync(http, cts.Token);
        using var page = await http.GetAsync("/", cts.Token);
        var exit = await server.StopAsync();

        await Assert.That(health.Trim()).IsEqualTo("ok");
        await Assert.That(roster.GetProperty("sessions").GetArrayLength()).IsEqualTo(0);
        await Assert.That(firstEvent.Name).IsEqualTo("roster");
        await Assert.That(JsonDocument.Parse(firstEvent.Data).RootElement.TryGetProperty("sessions", out _)).IsTrue();
        await Assert.That(page.Content.Headers.ContentType!.MediaType).IsEqualTo("text/html");
        if (!OperatingSystem.IsWindows())
        {
            // ctrl+c is the normal way to stop, so it is a clean exit
            await Assert.That(exit).IsEqualTo(0);
        }
    }

    [Test]
    public async Task A_busy_port_fails_fast_with_a_hint()
    {
        using var home = FakeHome.Create();
        var port = RunningServer.FreePort();
        await using var first = await RunningServer.StartAsync(home, port);

        var second = await MusterProcess.RunAsync(["serve", "--port", port.ToString()], agent: false, home.Environment);

        await Assert.That(second.ExitCode).IsEqualTo(1);
        await Assert.That(second.Stderr).Contains("already in use");
        await Assert.That(second.Stderr).Contains($"try: muster serve --port {port + 1}");
    }

    static async Task<(string Name, string Data)> FirstEventAsync(HttpClient http, CancellationToken ct)
    {
        using var response = await http.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        string? name = null;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.StartsWith("event: ", StringComparison.Ordinal))
            {
                name = line["event: ".Length..];
            }
            else if (line.StartsWith("data: ", StringComparison.Ordinal) && name is not null)
            {
                return (name, line["data: ".Length..]);
            }
        }
        throw new EndOfStreamException("the event stream closed before the first event");
    }
}
