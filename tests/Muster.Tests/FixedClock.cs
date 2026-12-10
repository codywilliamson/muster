namespace Muster.Tests;

// a clock the test moves by hand. timers still run on real time, which is all the server test needs
sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
