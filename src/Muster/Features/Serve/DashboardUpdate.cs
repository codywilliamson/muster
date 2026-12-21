using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Muster.Features.Update;
using Muster.Shared;
using Muster.Shared.Json;
using StatusCodes = Microsoft.AspNetCore.Http.StatusCodes;

namespace Muster.Features.Serve;

public sealed class DashboardUpdate(RunContext run, IPAddress bind, TimeProvider clock)
{
    static readonly TimeSpan CacheTime = TimeSpan.FromHours(6);
    readonly SemaphoreSlim _gate = new(1, 1);
    (ReleaseInfo Release, ReleaseVersion Current, ReleaseVersion Latest)? _cached;
    DateTimeOffset _checkedAt;
    bool _updated;
    readonly (long Length, DateTime LastWrite)? _installedFile = FileStamp(run.Env.ProcessPath);

    public async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        var isPost = HttpMethods.IsPost(request.Method);
        if (!HttpMethods.IsGet(request.Method) && !isPost)
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }
        if (!IPAddress.IsLoopback(bind) || context.Connection.RemoteIpAddress is not { } peer || !IPAddress.IsLoopback(peer)
            || !IsLocalHost(request.Host.Host) || !SameOrigin(request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        if (ReleaseVersion.Parse(run.Env.Version) is not { IsDevBuild: false } || !IsInstalledExe(run.Env.ProcessPath))
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }
        var pin = request.Headers["X-Muster-Update"];
        if (isPost && (!request.Headers.TryGetValue("Origin", out _) || pin.Count != 1))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await _gate.WaitAsync(context.RequestAborted);
        try
        {
            var updater = new UpdateCommand(run);
            if (!_updated && (_installedFile is null || _installedFile != FileStamp(run.Env.ProcessPath)))
            {
                context.Response.StatusCode = isPost ? StatusCodes.Status409Conflict : StatusCodes.Status204NoContent;
                return;
            }
            if (_cached is null || (!_updated && clock.GetUtcNow() - _checkedAt >= CacheTime))
            {
                _cached = await updater.CheckLatestAsync(context.RequestAborted);
                _checkedAt = clock.GetUtcNow();
            }
            var value = _cached.Value;
            var status = _updated ? UpdateStatus.UPDATED
                : value.Latest.IsNewerThan(value.Current) ? UpdateStatus.AVAILABLE : UpdateStatus.UP_TO_DATE;
            if (isPost)
            {
                if (status != UpdateStatus.AVAILABLE || !string.Equals(pin.ToString(), value.Latest.ToString(), StringComparison.Ordinal))
                {
                    context.Response.StatusCode = StatusCodes.Status409Conflict;
                    return;
                }
                await updater.InstallPinnedAsync(value.Release, value.Latest, context.RequestAborted);
                _updated = true;
                status = UpdateStatus.UPDATED;
            }
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.Body.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(
                new UpdateLine(null, value.Current.ToString(), null, value.Latest.ToString(), status), MusterJson.Readable.UpdateLine), context.RequestAborted);
        }
        catch (Exception e) when (e is MusterException or IOException or HttpRequestException)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.Body.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(
                new UpdateLine(null, run.Env.Version, null, _cached?.Latest.ToString() ?? "", "unavailable"),
                MusterJson.Readable.UpdateLine), context.RequestAborted);
        }
        finally
        {
            _gate.Release();
        }
    }

    static bool IsInstalledExe(string? path) => path is not null &&
        Path.GetFileNameWithoutExtension(path).Equals("muster", StringComparison.OrdinalIgnoreCase);

    static (long Length, DateTime LastWrite)? FileStamp(string? path)
    {
        if (path is null)
        {
            return null;
        }
        var file = new FileInfo(path);
        return file.Exists ? (file.Length, file.LastWriteTimeUtc) : null;
    }

    static bool IsLocalHost(string name) => name.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || IPAddress.TryParse(name, out var address) && IPAddress.IsLoopback(address);

    static bool SameOrigin(HttpRequest request)
    {
        if (request.Headers.TryGetValue("Sec-Fetch-Site", out var site)
            && (site.Count != 1 || site[0] is not ("same-origin" or "none")))
        {
            return false;
        }
        if (!request.Headers.TryGetValue("Origin", out var origin))
        {
            return true;
        }
        if (origin.Count != 1 || !Uri.TryCreate(origin[0], UriKind.Absolute, out var url))
        {
            return false;
        }
        return url.Scheme == request.Scheme && url.Host.Equals(request.Host.Host, StringComparison.OrdinalIgnoreCase)
            && url.Port == (request.Host.Port ?? (request.IsHttps ? 443 : 80));
    }
}
