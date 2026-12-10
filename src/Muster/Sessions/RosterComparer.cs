namespace Muster.Sessions;

// record equality compares Pulse by reference, so two scans of the same session never look equal without this
public static class RosterComparer
{
    static readonly int[] NoPulse = [];

    public static bool SameSessions(IReadOnlyList<SessionSnapshot> a, IReadOnlyList<SessionSnapshot> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (!SameSession(a[i], b[i]))
            {
                return false;
            }
        }
        return true;
    }

    public static bool SameSession(SessionSnapshot a, SessionSnapshot b) =>
        a with { Pulse = NoPulse } == b with { Pulse = NoPulse } && a.Pulse.SequenceEqual(b.Pulse);
}
