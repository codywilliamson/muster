namespace Muster.Sessions;

// polls every source, merges them into one sorted roster and says when it changed.
// a source that throws keeps its last good sessions for a while, so one bad poll never blanks it,
// and loses them after FAILED_POLLS_BEFORE_DROP failures in a row, so a broken source can't freeze them as working.
// directoryFound says whether an agent's directory exists right now; without it every source counts as found
public sealed class SessionRoster(IReadOnlyList<ISessionSource> sources, TimeProvider clock, Func<AgentKind, bool>? directoryFound = null)
{
    public static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(1);

    // about 30 s of polls. past that a source's last good sessions are too old to show as working
    public const int FAILED_POLLS_BEFORE_DROP = 30;

    readonly IReadOnlyList<SessionSnapshot>[] _lastGood = [.. sources.Select(_ => (IReadOnlyList<SessionSnapshot>)[])];
    readonly int[] _failuresInARow = new int[sources.Count];
    // files each source skipped on its latest successful scan
    readonly int[] _skipped = new int[sources.Count];
    volatile Roster _current = new(clock.GetUtcNow(), [], []);
    TaskCompletionSource _next = NewSignal();

    public Roster Current => _current;

    // completes on the next change. read it before Current so a change in between is never missed
    public Task NextChange => Volatile.Read(ref _next).Task;

    // how many scans have thrown since start, for doctor. never printed by the server
    public int SourceFailures { get; private set; }

    // one scan of every source. returns true when the sessions or a source's status changed
    public bool Poll()
    {
        var now = clock.GetUtcNow();
        for (var i = 0; i < sources.Count; i++)
        {
            try
            {
                var scan = sources[i].Scan(now);
                _lastGood[i] = scan.Sessions;
                _skipped[i] = scan.Skipped;
                _failuresInARow[i] = 0;
            }
            catch (Exception)
            {
                SourceFailures++;
                if (++_failuresInARow[i] >= FAILED_POLLS_BEFORE_DROP)
                {
                    _lastGood[i] = [];
                }
            }
        }

        var sessions = RosterOrder.Sort(_lastGood.SelectMany(list => list));
        var statuses = Statuses();
        var sessionsChanged = !RosterComparer.SameSessions(_current.Sessions, sessions);
        var changed = sessionsChanged || !_current.Sources.SequenceEqual(statuses);
        _current = new Roster(now, statuses, sessionsChanged ? sessions : _current.Sessions);
        if (changed)
        {
            Interlocked.Exchange(ref _next, NewSignal()).TrySetResult();
        }
        return changed;
    }

    // a missing directory wins over a failing scan: there is nothing to scan. failing wins over degraded, which needs a good scan that skipped files
    SourceStatus[] Statuses()
    {
        var statuses = new SourceStatus[sources.Count];
        for (var i = 0; i < sources.Count; i++)
        {
            var agent = sources[i].Agent;
            var health = directoryFound is not null && !directoryFound(agent) ? SourceHealth.Absent
                : _failuresInARow[i] > 0 ? SourceHealth.Failing
                : _skipped[i] > 0 ? SourceHealth.Degraded
                : SourceHealth.Ok;
            statuses[i] = new SourceStatus(agent, health, _lastGood[i].Count, _skipped[i]);
        }
        return statuses;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(POLL_INTERVAL, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                Poll();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
