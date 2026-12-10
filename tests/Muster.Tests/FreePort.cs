using System.Net;
using System.Net.Sockets;

namespace Muster.Tests;

static class FreePort
{
    // asks the os for a port, then lets it go. a tiny race, fine for tests
    public static int Next()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
