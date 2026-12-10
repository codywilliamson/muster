using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;

namespace Muster.Features.Serve;

// answers only requests addressed to a name this machine owns. a page on some other site can rebind its
// own hostname to 127.0.0.1 or a lan address (dns rebinding) and read the roster; its Host header gives it away.
// on every bind, since a wildcard bind answers on loopback too
public sealed class HostGuard
{
    const string LOCALHOST = "localhost";

    readonly HashSet<string> _names;

    HostGuard(HashSet<string> names) => _names = names;

    // localhost, this machine's own host name, and whatever --allow-host added. ip literals always pass
    public static HostGuard For(string machineName, IEnumerable<string> allowedNames)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { LOCALHOST };
        names.UnionWith(allowedNames.Where(name => name.Length > 0));
        if (machineName.Length > 0)
        {
            names.Add(machineName);
        }
        return new HostGuard(names);
    }

    public bool Allows(HostString host)
    {
        var name = host.Host;
        return name.Length > 0 && (_names.Contains(name) || IsIpLiteral(name));
    }

    public RequestDelegate Wrap(RequestDelegate next) => context =>
    {
        if (Allows(context.Request.Host))
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
        return Task.CompletedTask;
    };

    // a browser only sends an ip as Host when the user typed one, so no other site can be behind it
    static bool IsIpLiteral(string name)
    {
        if (name.StartsWith('[') && name.EndsWith(']'))
        {
            return IPAddress.TryParse(name[1..^1], out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6;
        }
        return IPAddress.TryParse(name, out var v4) && v4.AddressFamily == AddressFamily.InterNetwork;
    }
}
