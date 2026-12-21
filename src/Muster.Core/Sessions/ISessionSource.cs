namespace Muster.Sessions;

// reads one agent's session files. read-only: a source never writes under the agent's directory
public interface ISessionSource
{
    AgentKind Agent { get; }

    // called about once a second, so it must be cheap when nothing changed (stat, then read only what grew).
    // never throws for bad input: a broken file drops that one session, the rest still come back.
    // Skipped counts files it could stat but not read (not lines, not transient locks)
    ScanResult Scan(DateTimeOffset now);
}
