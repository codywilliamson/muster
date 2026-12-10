namespace Muster.Sessions.Cursor;

// what one composer looked like across scans: bubble growth for the pulse, and when its state last changed.
// bubbles carry no reliable per-message time, so history from before the first sighting adds nothing
sealed class CursorTrack
{
    // a big jump (muster asleep, db restored) still lands somewhere, but cannot flood memory
    const int MAX_EVENTS_PER_OBSERVATION = 1000;

    readonly Queue<long> _eventSeconds = new();
    int _lastBubbles = -1;
    long _lastUpdatedMs = -1;
    SessionState? _state;

    public DateTimeOffset StateSince { get; private set; }

    // a new bubble is one event each. without a bubble list (newer storage), a fresh write counts as one
    public void Observe(int bubbleCount, long updatedMs, DateTimeOffset now)
    {
        var added = _lastBubbles >= 0 && bubbleCount > _lastBubbles ? bubbleCount - _lastBubbles
            : _lastUpdatedMs >= 0 && updatedMs > _lastUpdatedMs && bubbleCount == 0 ? 1
            : 0;
        var seconds = now.ToUnixTimeSeconds();
        for (var i = 0; i < Math.Min(added, MAX_EVENTS_PER_OBSERVATION); i++)
        {
            _eventSeconds.Enqueue(seconds);
        }

        _lastBubbles = bubbleCount;
        _lastUpdatedMs = updatedMs;
    }

    // working or waiting counts from the write that flipped it (first sighting: the last write). idle is always the last write
    public void SetState(SessionState state, DateTimeOffset lastWrite)
    {
        if (_state != state || state == SessionState.Idle)
        {
            _state = state;
            StateSince = lastWrite;
        }
    }

    public int[] Pulse(DateTimeOffset now) => PulseBuckets.FromSeconds(_eventSeconds, now);
}
