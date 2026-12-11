using Muster.Sessions;

namespace Muster.Shared.Json;

public enum WaitReason
{
    // the session is blocked on the human
    NeedsYou,
    // the session was working and its turn ended
    Done,
}

// what `wait --json` prints: why it stopped waiting and the session as the roster has it
public sealed record WaitLine(WaitReason Reason, SessionSnapshot Session);
