namespace Muster.Sessions.Codex;

// one rollout file: identity from the head, then only the bytes that were appended
sealed class CodexRolloutTracker(string path)
{
    readonly JsonlTail _tail = new(path);
    long _seenLength = -1;
    DateTime _seenWriteUtc;

    public CodexRolloutState State { get; } = new();

    // stat comes from the directory listing, so an idle file costs nothing here
    public void Refresh(FileInfo info)
    {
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
            CodexRolloutHead.Read(path, State);
        }

        _tail.ReadNew(line => CodexLineReader.Apply(State, line));
    }
}
