namespace Muster.Tests.Cursor;

static class CursorTestClock
{
    public static readonly DateTimeOffset NOW = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan WINDOW = TimeSpan.FromHours(6);

    public static DateTimeOffset Ago(int seconds) => NOW - TimeSpan.FromSeconds(seconds);

    public static DateTimeOffset Ago(TimeSpan span) => NOW - span;
}
