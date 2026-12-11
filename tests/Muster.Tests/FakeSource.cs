using Muster.Sessions;

namespace Muster.Tests;

// a source whose sessions the test sets directly; Fail makes the next scans throw
sealed class FakeSource(AgentKind agent) : ISessionSource
{
    public AgentKind Agent => agent;

    public List<SessionSnapshot> Sessions { get; } = [];

    public bool Fail { get; set; }

    public int Skipped { get; set; }

    public int Scans { get; private set; }

    public ScanResult Scan(DateTimeOffset now)
    {
        Scans++;
        if (Fail)
        {
            throw new IOException("disk went away");
        }
        return new ScanResult([.. Sessions], Skipped);
    }
}
