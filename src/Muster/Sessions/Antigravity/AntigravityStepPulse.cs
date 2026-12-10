namespace Muster.Sessions.Antigravity;

// steps per minute for one conversation, from step_count growth seen across scans. the db keeps per-step
// times only inside protobuf blobs, so history from before the first sighting is unknown and adds nothing
sealed class AntigravityStepPulse
{
    // a big jump (muster asleep, db restored) still lands somewhere, but cannot flood memory
    const int MAX_EVENTS_PER_OBSERVATION = 1000;

    readonly Queue<long> _eventSeconds = new();
    int _lastSteps = -1;

    public void Observe(int stepCount, DateTimeOffset at)
    {
        if (_lastSteps >= 0 && stepCount > _lastSteps)
        {
            var seconds = at.ToUnixTimeSeconds();
            var added = Math.Min(stepCount - _lastSteps, MAX_EVENTS_PER_OBSERVATION);
            for (var i = 0; i < added; i++)
            {
                _eventSeconds.Enqueue(seconds);
            }
        }

        _lastSteps = stepCount;
    }

    public int[] Build(DateTimeOffset now) => PulseBuckets.FromSeconds(_eventSeconds, now);
}
