using Muster.Sessions;
using Muster.Shared.Json;

namespace Muster.Features.Wait;

// fed the roster after every poll, says when a session did what the caller waits for.
// needs you counts from the first look, because the human still has to act on it.
// done needs a session seen working by this watch that is idle now, so a turn that ended before the wait started doesn't count.
// a stale idle (the agent still marks the turn active) is not an end
public sealed class WaitWatch(WaitTarget target, string? idPrefix)
{
    readonly HashSet<(AgentKind Agent, string Id)> _seenWorking = [];

    // the first match in roster order, which puts needs you ahead of done
    public WaitLine? Observe(IReadOnlyList<SessionSnapshot> sessions)
    {
        WaitLine? match = null;
        foreach (var session in sessions)
        {
            if (Reason(session) is { } reason && Wanted(reason) && InScope(session))
            {
                match ??= new WaitLine(reason, session);
            }
        }
        return match;
    }

    WaitReason? Reason(SessionSnapshot session)
    {
        var key = (session.Agent, session.Id);
        switch (session.State)
        {
            case SessionState.NeedsYou:
                return WaitReason.NeedsYou;
            case SessionState.Working:
                _seenWorking.Add(key);
                return null;
            default:
                // quiet but still active by the agent's own data: not an end, and the key stays so the real end fires later
                if (session.Stale)
                {
                    return null;
                }
                // a prompt in the middle keeps the session in the set, so working, needs you, idle still ends as done
                return _seenWorking.Remove(key) ? WaitReason.Done : null;
        }
    }

    bool Wanted(WaitReason reason) => target switch
    {
        WaitTarget.NeedsYou => reason == WaitReason.NeedsYou,
        WaitTarget.Done => reason == WaitReason.Done,
        _ => true,
    };

    bool InScope(SessionSnapshot session) => string.IsNullOrEmpty(idPrefix) || session.Id.StartsWith(idPrefix, StringComparison.Ordinal);
}
