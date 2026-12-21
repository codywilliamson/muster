namespace Muster.Sessions;

public enum SourceHealth
{
    // the directory is there and the last scan worked
    Ok,
    // the last scan threw. its sessions are the last good ones, until SessionRoster drops them
    Failing,
    // the last scan worked but skipped files it could stat and not read. its other sessions are fine
    Degraded,
    // the agent's directory isn't on this machine
    Absent,
}

// how one agent's source is doing. no path and no error text: this goes to the dashboard as is
public sealed record SourceStatus(AgentKind Agent, SourceHealth Status, int Sessions, int Skipped);
