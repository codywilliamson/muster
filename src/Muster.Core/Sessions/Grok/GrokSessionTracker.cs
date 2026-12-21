namespace Muster.Sessions.Grok;

// one session dir: re-reads summary.json and signals.json only when they change, tails updates.jsonl
sealed class GrokSessionTracker(string sessionDirectory)
{
    const string SUMMARY_FILE = "summary.json";
    const string SIGNALS_FILE = "signals.json";
    const string UPDATES_FILE = "updates.jsonl";

    readonly string _summaryPath = Path.Combine(sessionDirectory, SUMMARY_FILE);
    readonly string _signalsPath = Path.Combine(sessionDirectory, SIGNALS_FILE);
    readonly JsonlTail _updates = new(Path.Combine(sessionDirectory, UPDATES_FILE));
    GrokFileStamp _summary = GrokFileStamp.Missing;
    GrokFileStamp _signals = GrokFileStamp.Missing;
    GrokFileStamp _updatesStamp = GrokFileStamp.Missing;

    public GrokSessionState State { get; } = new();

    // the summary.json on disk is there but could not be read as a session. stays true until the file changes,
    // except while it was written within the grace window and may still be half written
    public bool Unreadable { get; private set; }

    bool _summaryBroken;

    // a readable summary.json was seen and the file is still there
    public bool IsSession => _summary.Exists && State.Id is not null;

    // newest write across the session's files
    public DateTimeOffset WrittenAt
    {
        get
        {
            var newest = _summary.WrittenUtc;
            newest = _signals.WrittenUtc > newest ? _signals.WrittenUtc : newest;
            newest = _updatesStamp.WrittenUtc > newest ? _updatesStamp.WrittenUtc : newest;
            return new DateTimeOffset(newest, TimeSpan.Zero);
        }
    }

    // three stats when nothing changed
    public void Refresh(DateTimeOffset now)
    {
        var summary = GrokFileStamp.Of(_summaryPath);
        if (summary != _summary)
        {
            // a broken rewrite keeps what the last good read found
            var read = summary.Exists ? GrokSummaryReader.Read(_summaryPath, State) : GrokFileRead.Ok;
            if (read != GrokFileRead.Busy)
            {
                _summary = summary;
                _summaryBroken = read == GrokFileRead.Broken;
            }
        }

        Unreadable = _summaryBroken && !WriteGrace.IsRecent(_summary.WrittenAt, now);

        if (!IsSession)
        {
            return;
        }

        var signals = GrokFileStamp.Of(_signalsPath);
        if (signals != _signals)
        {
            _signals = signals;
            GrokSignalsReader.Read(_signalsPath, State);
        }

        var updates = GrokFileStamp.Of(_updates.Path);
        if (updates != _updatesStamp)
        {
            if (updates.Length < _updatesStamp.Length)
            {
                // the tail starts over on a shorter file, and its steps would land on top of the old ones
                State.Trail.Clear();
            }

            _updatesStamp = updates;
            _updates.ReadNew(line => GrokUpdateReader.Apply(State, line));
        }
    }
}
