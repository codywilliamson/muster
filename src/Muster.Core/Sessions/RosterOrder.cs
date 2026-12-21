namespace Muster.Sessions;

// the order every surface shows: needs you first, then working, then idle, freshest state first
public static class RosterOrder
{
    public static IReadOnlyList<SessionSnapshot> Sort(IEnumerable<SessionSnapshot> sessions) =>
        [.. sessions
            .OrderBy(s => Rank(s.State))
            .ThenByDescending(s => s.StateSince)
            .ThenBy(s => s.Id, StringComparer.Ordinal)];

    static int Rank(SessionState state) => state switch
    {
        SessionState.NeedsYou => 0,
        SessionState.Working => 1,
        _ => 2,
    };
}
