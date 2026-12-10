namespace Muster.Sessions.Claude;

// tails one session's transcript. stats first, and reads only when the file changed
public sealed class TranscriptFollower(string projectsDirectory, string sessionId)
{
    static readonly TimeSpan LookupRetry = TimeSpan.FromSeconds(5);

    JsonlTail? _tail;
    DateTimeOffset _nextLookup = DateTimeOffset.MinValue;
    long _lastLength = -1;
    DateTime _lastWriteUtc;

    public TranscriptState State { get; private set; } = new();

    // null until the transcript is found
    public string? TranscriptPath => _tail?.Path;

    public void Refresh(string cwd, DateTimeOffset now)
    {
        if (_tail is null)
        {
            if (now < _nextLookup)
            {
                return;
            }

            var path = TranscriptLocator.Find(projectsDirectory, sessionId, cwd);
            if (path is null)
            {
                _nextLookup = now + LookupRetry;
                return;
            }

            _tail = new JsonlTail(path);
        }

        try
        {
            var info = new FileInfo(_tail.Path);
            if (!info.Exists)
            {
                // deleted: forget it and look again
                _tail = null;
                return;
            }

            if (info.Length == _lastLength && info.LastWriteTimeUtc == _lastWriteUtc)
            {
                return;
            }

            if (info.Length < _lastLength)
            {
                State = new TranscriptState();
            }

            _lastLength = info.Length;
            _lastWriteUtc = info.LastWriteTimeUtc;
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        var state = State;
        _tail.ReadNew(raw =>
        {
            var line = TranscriptLineParser.Parse(raw);
            if (line is not null)
            {
                state.Apply(line, now);
            }
        });
    }
}
