namespace Muster.Tests.Antigravity;

static class AntigravityTestClock
{
    public static readonly DateTimeOffset NOW = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan WINDOW = TimeSpan.FromHours(6);

    public static DateTimeOffset Ago(TimeSpan span) => NOW - span;

    public static DateTimeOffset Ago(int seconds) => NOW - TimeSpan.FromSeconds(seconds);
}
