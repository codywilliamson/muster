namespace Muster.Sessions;

public enum SessionBay
{
    NeedsYou,
    YourMove,
    Working,
    StandingBy,
    Done,
}

public sealed class SessionAttention
{
    static readonly TimeSpan FreshIdle = TimeSpan.FromMinutes(15);
    readonly Dictionary<(AgentKind Agent, string Id), DateTimeOffset> _done = [];

    public SessionBay Bay(SessionSnapshot session, DateTimeOffset now)
    {
        if (session.State == SessionState.Idle && _done.TryGetValue((session.Agent, session.Id), out var since) && since == session.StateSince)
        {
            return SessionBay.Done;
        }

        return session.State switch
        {
            SessionState.NeedsYou => SessionBay.NeedsYou,
            SessionState.Working => SessionBay.Working,
            _ when session.Stale || now - session.StateSince >= FreshIdle => SessionBay.StandingBy,
            _ => SessionBay.YourMove,
        };
    }

    public void ToggleDone(SessionSnapshot session)
    {
        var key = (session.Agent, session.Id);
        if (session.State != SessionState.Idle || (_done.TryGetValue(key, out var since) && since == session.StateSince))
        {
            _done.Remove(key);
        }
        else
        {
            _done[key] = session.StateSince;
        }
    }

    public void Reconcile(IReadOnlyList<SessionSnapshot> sessions)
    {
        if (_done.Count == 0)
        {
            return;
        }
        var active = new HashSet<(AgentKind, string, DateTimeOffset)>();
        foreach (var session in sessions)
        {
            if (session.State == SessionState.Idle)
            {
                active.Add((session.Agent, session.Id, session.StateSince));
            }
        }
        foreach (var (key, since) in _done)
        {
            if (!active.Contains((key.Agent, key.Id, since)))
            {
                _done.Remove(key);
            }
        }
    }
}
