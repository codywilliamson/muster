using System.Diagnostics;

namespace Muster.Sessions;

// is the app that writes an agent's sqlite db running, by process name. ReadOnlySqlite needs it to pick between a
// live read and an immutable one. sources ask on every scan the db changed, and a busy db changes every second
public sealed class OwnerProcess(IReadOnlyList<string> names, Func<IReadOnlyList<string>, bool> anyRunning, Func<TimeSpan> elapsed)
{
    // long enough that a busy source lists processes every few polls, not every poll. short, because an owner that
    // quit inside it still reads as running for one more live open, the side that can write
    public static readonly TimeSpan CACHE_FOR = TimeSpan.FromSeconds(3);

    static readonly long STARTED = Stopwatch.GetTimestamp();

    TimeSpan? _askedAt;
    bool _running;

    // the production probe for one agent, on the real process table and a monotonic clock
    public static Func<bool> Named(params string[] names) =>
        new OwnerProcess(names, ProcessNames.AnyRunning, () => Stopwatch.GetElapsedTime(STARTED)).IsRunning;

    public bool IsRunning()
    {
        var now = elapsed();
        if (_askedAt is { } at && now - at < CACHE_FOR)
        {
            return _running;
        }

        _running = anyRunning(names);
        _askedAt = now;
        return _running;
    }
}
