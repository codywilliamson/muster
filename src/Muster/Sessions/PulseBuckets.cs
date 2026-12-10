namespace Muster.Sessions;

// events per minute for the PULSE_MINUTES minutes ending at now, oldest first, from a queue of unix seconds
static class PulseBuckets
{
    const int SECONDS_PER_MINUTE = 60;
    const long WINDOW_SECONDS = (long)SessionSnapshot.PULSE_MINUTES * SECONDS_PER_MINUTE;

    public static int[] FromSeconds(Queue<long> eventSeconds, DateTimeOffset now)
    {
        Prune(eventSeconds, now);
        var nowSeconds = now.ToUnixTimeSeconds();
        var buckets = new int[SessionSnapshot.PULSE_MINUTES];
        foreach (var seconds in eventSeconds)
        {
            var age = Math.Max(0, nowSeconds - seconds);
            if (age < WINDOW_SECONDS)
            {
                buckets[SessionSnapshot.PULSE_MINUTES - 1 - (int)(age / SECONDS_PER_MINUTE)]++;
            }
        }

        return buckets;
    }

    // drops events older than the window, oldest first
    public static void Prune(Queue<long> eventSeconds, DateTimeOffset now)
    {
        var nowSeconds = now.ToUnixTimeSeconds();
        while (eventSeconds.Count > 0 && nowSeconds - eventSeconds.Peek() >= WINDOW_SECONDS)
        {
            eventSeconds.Dequeue();
        }
    }
}
