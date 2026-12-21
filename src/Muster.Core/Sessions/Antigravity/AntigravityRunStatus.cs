namespace Muster.Sessions.Antigravity;

enum AntigravityRunStatus
{
    Busy,
    Idle,
    Unknown,
}

// the status column holds CASCADE_RUN_STATUS_* names. IDLE is seen on disk; RUNNING, BUSY and CANCELING
// are the other names in the language server binary and are taken to mean a turn is in flight
static class AntigravityRunStatusParser
{
    public static AntigravityRunStatus Parse(string status) => status switch
    {
        "CASCADE_RUN_STATUS_RUNNING" or "CASCADE_RUN_STATUS_BUSY" or "CASCADE_RUN_STATUS_CANCELING" => AntigravityRunStatus.Busy,
        "CASCADE_RUN_STATUS_IDLE" => AntigravityRunStatus.Idle,
        _ => AntigravityRunStatus.Unknown,
    };
}
