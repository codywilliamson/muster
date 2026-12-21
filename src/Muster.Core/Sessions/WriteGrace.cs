namespace Muster.Sessions;

// a file written this recently may be half written, so an unparseable or empty one doesn't count as skipped yet.
// age comes from the scan's clock, never DateTime.Now. a write time in the future is not recent, so it still counts
static class WriteGrace
{
    public static readonly TimeSpan WINDOW = TimeSpan.FromSeconds(5);

    public static bool IsRecent(DateTimeOffset writtenAt, DateTimeOffset now)
    {
        var age = now - writtenAt;
        return age >= TimeSpan.Zero && age < WINDOW;
    }

    public static bool IsRecent(DateTime writtenUtc, DateTimeOffset now) =>
        IsRecent(new DateTimeOffset(writtenUtc, TimeSpan.Zero), now);
}
