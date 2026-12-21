using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Muster.Sessions;
using Muster.Shared;
using Muster.Shared.Json;

namespace Muster.Features.Serve;

// kestrel with no config files, no logging, no lifetime of its own.
// the empty builder matters: the slim one reads appsettings.json from the cwd, and muster is often run inside a web project
public sealed class DashboardServer : IAsyncDisposable
{
    static readonly TimeSpan SHUTDOWN_TIMEOUT = TimeSpan.FromSeconds(2);
    const string JSON = "application/json; charset=utf-8";
    const string NO_CACHE = "no-cache";
    static readonly string[] GetAndHead = [HttpMethods.Get, HttpMethods.Head];

    readonly WebApplication _app;

    DashboardServer(WebApplication app, Uri url, bool dashboardBuilt)
    {
        _app = app;
        Url = url;
        DashboardBuilt = dashboardBuilt;
    }

    public Uri Url { get; }

    public bool DashboardBuilt { get; }

    public static async Task<DashboardServer> StartAsync(SessionRoster roster, IPAddress address, int port, HostGuard guard, TimeProvider clock, CancellationToken ct, RunContext? run = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Listen(address, port);
        });
        builder.Services.AddRoutingCore();
        builder.Services.AddSingleton<IHostLifetime, QuietLifetime>();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = SHUTDOWN_TIMEOUT);
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.Use(SecurityHeaders.Wrap);
        // every bind, not just loopback: a wildcard bind answers on 127.0.0.1 as well
        app.Use(guard.Wrap);

        var assets = DashboardAssets.FromExe();
        var events = new RosterEvents(roster, clock, app.Lifetime.ApplicationStopping);
        app.MapMethods("/healthz", GetAndHead, Healthz);
        app.MapMethods("/api/roster", GetAndHead, context => WriteRosterAsync(context, roster));
        app.MapGet("/api/events", events.HandleAsync);
        if (run is not null)
        {
            var update = new DashboardUpdate(run, address, clock);
            app.MapMethods("/api/update", [HttpMethods.Get, HttpMethods.Post], update.HandleAsync);
        }
        // the default fallback pattern skips paths with a file extension, which is every asset
        app.MapFallback("/{**path}", context => ServeAssetAsync(context, assets));

        try
        {
            await app.StartAsync(ct);
        }
        catch (Exception e) when (IsAddressInUse(e))
        {
            await app.DisposeAsync();
            throw new MusterException($"port {port} on {address} is already in use, maybe another muster is running there",
                $"try: {AppInfo.NAME} serve --port {port + 1}");
        }

        return new DashboardServer(app, new Uri($"http://{UrlHost(address)}:{port}/"), assets.Built);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
    }

    static Task Healthz(HttpContext context)
    {
        context.Response.ContentType = "text/plain; charset=utf-8";
        return HttpMethods.IsHead(context.Request.Method) ? Task.CompletedTask : context.Response.WriteAsync("ok\n");
    }

    static Task WriteRosterAsync(HttpContext context, SessionRoster roster)
    {
        context.Response.ContentType = JSON;
        context.Response.Headers.CacheControl = NO_CACHE;
        return HttpMethods.IsHead(context.Request.Method) ? Task.CompletedTask : context.Response.Body.WriteAsync(RosterJson.SerializeUtf8(roster.Current)).AsTask();
    }

    static Task ServeAssetAsync(HttpContext context, DashboardAssets assets)
    {
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return Task.CompletedTask;
        }

        if (assets.Find(context.Request.Path.Value ?? "/") is not { } asset)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        context.Response.ContentType = asset.ContentType;
        context.Response.Headers.CacheControl = NO_CACHE;
        context.Response.ContentLength = asset.Bytes.Length;
        return HttpMethods.IsHead(context.Request.Method) ? Task.CompletedTask : context.Response.Body.WriteAsync(asset.Bytes).AsTask();
    }

    static bool IsAddressInUse(Exception e)
    {
        for (Exception? inner = e; inner is not null; inner = inner.InnerException)
        {
            if (inner is AddressInUseException)
            {
                return true;
            }
        }
        return false;
    }

    // a wildcard bind is reachable on localhost too, and that is the address worth printing
    static string UrlHost(IPAddress address) =>
        address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ? "localhost"
        : address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{address}]"
        : address.ToString();
}

// muster's own ctrl+c handling owns shutdown; the default console lifetime would race it for the signal
sealed class QuietLifetime : IHostLifetime
{
    public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
