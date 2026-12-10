namespace Muster.Sessions.Opencode;

// parts per minute for the PULSE_MINUTES minutes ending at now, oldest first
static class OpencodePulse
{
    const long MS_PER_MINUTE = 60_000;

    public static int[] Build(IReadOnlyList<long> partMs, DateTimeOffset now)
    {
        var nowMs = now.ToUnixTimeMilliseconds();
        var buckets = new int[SessionSnapshot.PULSE_MINUTES];
        foreach (var created in partMs)
        {
            var age = Math.Max(0, nowMs - created);
            var minutesAgo = age / MS_PER_MINUTE;
            if (minutesAgo < SessionSnapshot.PULSE_MINUTES)
            {
                buckets[SessionSnapshot.PULSE_MINUTES - 1 - (int)minutesAgo]++;
            }
        }

        return buckets;
    }
}
