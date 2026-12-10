using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Muster.Features.Serve;
using Muster.Sessions;

namespace Muster.Tests;

// the real kestrel server on a free loopback port, fed by a fake source
public class DashboardServerTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    static readonly HostGuard Guard = HostGuard.For("testbox", []);

    sealed class Harness : IAsyncDisposable
    {
        readonly CancellationTokenSource _stop = new();
        readonly Task _polling;

        Harness(FakeSource source, SessionRoster roster, DashboardServer server)
        {
            Source = source;
            Server = server;
            Http = new HttpClient { BaseAddress = server.Url, Timeout = Patience };
            _polling = roster.RunAsync(_stop.Token);
        }

        public FakeSource Source { get; }

        public DashboardServer Server { get; }

        public HttpClient Http { get; }

        public static async Task<Harness> StartAsync(IPAddress? address = null)
        {
            var source = new FakeSource(AgentKind.Claude);
            source.Sessions.Add(Sessions.Make("c1"));
            var roster = new SessionRoster([source], TimeProvider.System);
            roster.Poll();
            var port = FreePort.Next();
            var server = await DashboardServer.StartAsync(roster, address ?? IPAddress.Loopback, port, Guard, TimeProvider.System, CancellationToken.None);
            var harness = new Harness(source, roster, server);
            // a wildcard bind prints localhost; talk to it over plain 127.0.0.1 so the rebinding case is the real one
            harness.Http.BaseAddress = new Uri($"http://127.0.0.1:{port}/");
            return harness;
        }

        public async ValueTask DisposeAsync()
        {
            Http.Dispose();
            await _stop.CancelAsync();
            await _polling;
            await Server.DisposeAsync();
        }
    }

    [Test]
    public async Task Healthz_and_roster_answer()
    {
        await using var h = await Harness.StartAsync();

        var health = await h.Http.GetStringAsync("/healthz");
        using var roster = await h.Http.GetAsync("/api/roster");
        var body = JsonDocument.Parse(await roster.Content.ReadAsStringAsync()).RootElement;

        await Assert.That(health.Trim()).IsEqualTo("ok");
        await Assert.That(roster.Content.Headers.ContentType!.MediaType).IsEqualTo("application/json");
        await Assert.That(roster.Headers.CacheControl!.NoCache).IsTrue();
        await Assert.That(body.GetProperty("sessions")[0].GetProperty("id").GetString()).IsEqualTo("c1");
    }

    [Test]
    public async Task Events_send_the_roster_on_connect_and_a_state_change_within_about_a_second()
    {
        await using var h = await Harness.StartAsync();
        using var cts = new CancellationTokenSource(Patience);
        using var response = await h.Http.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        var events = new SseReader(await response.Content.ReadAsStreamAsync(cts.Token));

        var first = await events.NextAsync(cts.Token);
        h.Source.Sessions[0] = h.Source.Sessions[0] with { State = SessionState.NeedsYou };
        var clock = Stopwatch.StartNew();
        var second = await events.NextAsync(cts.Token);
        var latency = clock.Elapsed;

        await Assert.That(response.Content.Headers.ContentType!.MediaType).IsEqualTo("text/event-stream");
        await Assert.That(first.Event).IsEqualTo("roster");
        await Assert.That(first.Data).Contains("\"state\":\"working\"");
        await Assert.That(second.Data).Contains("\"state\":\"needs_you\"");
        // one poll interval plus scheduling slack
        await Assert.That(latency).IsLessThan(TimeSpan.FromMilliseconds(1500));
        Console.WriteLine($"sse change latency: {latency.TotalMilliseconds:0}ms");
    }

    [Test]
    public async Task The_dashboard_page_is_served_without_caching()
    {
        await using var h = await Harness.StartAsync();

        using var page = await h.Http.GetAsync("/");

        await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(page.Content.Headers.ContentType!.MediaType).IsEqualTo("text/html");
        await Assert.That(page.Headers.CacheControl!.NoCache).IsTrue();
        await Assert.That(await page.Content.ReadAsStringAsync()).Contains("<html");
    }

    [Test]
    public async Task Paths_with_a_file_extension_reach_the_assets()
    {
        await using var h = await Harness.StartAsync();

        using var page = await h.Http.GetAsync("/index.html");

        await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(page.Content.Headers.ContentType!.MediaType).IsEqualTo("text/html");
    }

    [Test]
    public async Task Unknown_files_are_404()
    {
        await using var h = await Harness.StartAsync();

        using var missing = await h.Http.GetAsync("/nope.js");
        using var escape = await h.Http.GetAsync("/../../secret.txt");

        await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(escape.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task A_foreign_host_header_is_refused_on_loopback()
    {
        await using var h = await Harness.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/roster");
        request.Headers.Host = "attacker.example";

        using var response = await h.Http.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MisdirectedRequest);
    }

    [Test]
    public async Task A_foreign_host_header_is_refused_on_a_wildcard_bind_too()
    {
        await using var h = await Harness.StartAsync(IPAddress.Any);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/roster");
        request.Headers.Host = "attacker.example";

        using var response = await h.Http.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MisdirectedRequest);
    }

    [Test]
    public async Task The_machine_name_and_ip_literals_pass_the_guard()
    {
        await using var h = await Harness.StartAsync();
        using var byName = new HttpRequestMessage(HttpMethod.Get, "/healthz");
        byName.Headers.Host = "testbox";

        using var named = await h.Http.SendAsync(byName);
        using var literal = await h.Http.GetAsync("/healthz");

        await Assert.That(named.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(literal.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    [Arguments("/")]
    [Arguments("/api/roster")]
    [Arguments("/healthz")]
    [Arguments("/nope.js")]
    public async Task Every_response_carries_the_security_headers(string path)
    {
        await using var h = await Harness.StartAsync();

        using var response = await h.Http.GetAsync(path);

        await Assert.That(response.Headers.GetValues("Content-Security-Policy").Single()).IsEqualTo(SecurityHeaders.CONTENT_SECURITY_POLICY);
        await Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single()).IsEqualTo("nosniff");
        await Assert.That(response.Headers.GetValues("Referrer-Policy").Single()).IsEqualTo("no-referrer");
    }

    [Test]
    public async Task A_refused_host_still_gets_the_security_headers()
    {
        await using var h = await Harness.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Host = "attacker.example";

        using var response = await h.Http.SendAsync(request);

        await Assert.That(response.Headers.Contains("X-Content-Type-Options")).IsTrue();
    }

    [Test]
    [Arguments("/api/roster")]
    [Arguments("/healthz")]
    [Arguments("/")]
    public async Task Head_answers_like_get_without_a_body(string path)
    {
        await using var h = await Harness.StartAsync();

        using var response = await h.Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, path));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await response.Content.ReadAsByteArrayAsync()).IsEmpty();
    }

    [Test]
    public async Task A_busy_port_is_a_clear_error_with_a_next_port()
    {
        await using var h = await Harness.StartAsync();
        var roster = new SessionRoster([], TimeProvider.System);

        var error = await Assert.That(async () => { await using var _ = await DashboardServer.StartAsync(roster, IPAddress.Loopback, h.Server.Url.Port, Guard, TimeProvider.System, CancellationToken.None); })
            .Throws<Muster.Shared.MusterException>();

        await Assert.That(error!.Message).Contains("already in use");
        await Assert.That(error.Hint).Contains($"--port {h.Server.Url.Port + 1}");
    }
}
