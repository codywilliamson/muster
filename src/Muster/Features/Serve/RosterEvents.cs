using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Muster.Sessions;
using Muster.Shared.Json;

namespace Muster.Features.Serve;

// server-sent events: the roster on connect and on every change, a comment line when it's quiet
// so proxies and the browser keep the connection open
public sealed class RosterEvents(SessionRoster roster, TimeProvider clock, CancellationToken stopping)
{
    public static readonly TimeSpan HEARTBEAT = TimeSpan.FromSeconds(15);
    const int RETRY_MS = 1000;

    static readonly byte[] EventPrefix = "event: roster\ndata: "u8.ToArray();
    static readonly byte[] EventEnd = "\n\n"u8.ToArray();
    static readonly byte[] Heartbeat = ": heartbeat\n\n"u8.ToArray();
    static readonly byte[] Retry = Encoding.UTF8.GetBytes($"retry: {RETRY_MS}\n\n");

    public async Task HandleAsync(HttpContext context)
    {
        var response = context.Response;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping);
        var ct = linked.Token;

        try
        {
            await WriteAsync(response, Retry, ct);
            var next = roster.NextChange;
            await WriteRosterAsync(response, roster.Current, ct);
            while (true)
            {
                try
                {
                    await next.WaitAsync(HEARTBEAT, clock, ct);
                    next = roster.NextChange;
                    await WriteRosterAsync(response, roster.Current, ct);
                }
                catch (TimeoutException)
                {
                    await WriteAsync(response, Heartbeat, ct);
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            // the browser went away or the server is stopping
        }
    }

    static async Task WriteRosterAsync(HttpResponse response, Roster current, CancellationToken ct)
    {
        await response.Body.WriteAsync(EventPrefix, ct);
        await response.Body.WriteAsync(RosterJson.SerializeUtf8(current), ct);
        await WriteAsync(response, EventEnd, ct);
    }

    static async Task WriteAsync(HttpResponse response, byte[] bytes, CancellationToken ct)
    {
        await response.Body.WriteAsync(bytes, ct);
        await response.Body.FlushAsync(ct);
    }
}
