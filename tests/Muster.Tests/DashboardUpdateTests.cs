using System.Net;
using Microsoft.AspNetCore.Http;
using Muster.Features.Serve;
using Muster.Shared;
using Muster.Shared.Output;

namespace Muster.Tests;

public class DashboardUpdateTests
{
    static DefaultHttpContext Request(string method = "GET")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Host = new HostString("localhost", 4590);
        context.Request.Scheme = "http";
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Response.Body = new MemoryStream();
        return context;
    }

    static DashboardUpdate Handler(IPAddress? bind = null, bool installed = false) => new(
        new RunContext("serve", installed ? TestEnv.Create() with { Version = "1.0.0", ProcessPath = "muster.exe" } : TestEnv.Create(),
            OutputMode.Agent, new PlainReporter(verbose: false)),
        bind ?? IPAddress.Loopback, TimeProvider.System);

    [Test]
    public async Task Dev_build_has_no_update_endpoint()
    {
        var context = Request();
        await Handler().HandleAsync(context);
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status204NoContent);
    }

    [Test]
    public async Task Remote_bind_and_peer_are_rejected()
    {
        var remoteBind = Request();
        await Handler(IPAddress.Any).HandleAsync(remoteBind);
        var remotePeer = Request();
        remotePeer.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.1");
        await Handler().HandleAsync(remotePeer);
        await Assert.That(remoteBind.Response.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
        await Assert.That(remotePeer.Response.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    [Test]
    public async Task Cross_site_get_and_post_are_rejected()
    {
        var crossSite = Request();
        crossSite.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        await Handler().HandleAsync(crossSite);
        var wrongOrigin = Request("POST");
        wrongOrigin.Request.Headers.Origin = "http://example.com";
        await Handler().HandleAsync(wrongOrigin);
        await Assert.That(crossSite.Response.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
        await Assert.That(wrongOrigin.Response.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    [Test]
    public async Task Post_requires_a_version_pin()
    {
        var context = Request("POST");
        context.Request.Headers.Origin = "http://localhost:4590";
        await Handler(installed: true).HandleAsync(context);
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }
}
