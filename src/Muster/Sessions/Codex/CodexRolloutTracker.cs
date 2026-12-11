namespace Muster.Sessions.Codex;

// one rollout file: identity from the head, then only the bytes that were appended
sealed class CodexRolloutTracker(string path)
{
    readonly JsonlTail _tail = new(path);
    long _seenLength = -1;
    DateTime _seenWriteUtc;

    public CodexRolloutState State { get; } = new();

    // the head could not give this file an identity. kept while the stamp is unchanged so the status doesn't flap,
    // except while the file was written within the grace window and may still be half written
    public bool Unreadable { get; private set; }

    bool _headBroken;

    // stat comes from the directory listing, so an idle file costs nothing here
    public void Refresh(FileInfo info, DateTimeOffset now)
    {
        Unreadable = _headBroken && State.Id is null && !WriteGrace.IsRecent(info.LastWriteTimeUtc, now);
        if (info.Length == _seenLength && info.LastWriteTimeUtc == _seenWriteUtc)
        {
            return;
        }

        if (info.Length < _seenLength)
        {
            // the tail starts over on a shorter file, and its steps would land on top of the old ones
            State.Trail.Clear();
        }

        _seenLength = info.Length;
        _seenWriteUtc = info.LastWriteTimeUtc;
        if (State.Id is null)
        {
            var head = CodexRolloutHead.Read(path, State);
            if (head is null)
            {
                // locked: keep the last verdict and look at the head again next scan
                _seenLength = -1;
            }
            else
            {
                _headBroken = head.Value;
            }

            Unreadable = _headBroken && State.Id is null && !WriteGrace.IsRecent(info.LastWriteTimeUtc, now);
        }

        _tail.ReadNew(line => CodexLineReader.Apply(State, line));
    }
}
