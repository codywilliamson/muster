namespace Muster.Sessions.Claude;

// one subagent's files. the meta is re-read only when its size or write time changes,
// and the transcript is tailed only while the subagent is working
sealed class SubagentTracker(string metaPath, string transcriptPath)
{
    const int MAX_META_BYTES = 64 * 1024;
    // the latest tool call is near the end, so the first read of a big transcript starts this far back
    const long ACTIVITY_INITIAL_BYTES = 256 * 1024;

    (long Length, DateTime WrittenUtc)? _metaStamp;
    (long Length, DateTime WrittenUtc)? _transcriptStamp;
    JsonlTail? _tail;
    bool _startRead;

    public SubagentMeta? Meta { get; private set; }
    public DateTimeOffset WrittenAt { get; private set; }
    public string? Activity { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }

    // the listing already carries size and write time, so this costs nothing when nothing changed
    public void Refresh(FileInfo meta, FileInfo? transcript)
    {
        WrittenAt = new DateTimeOffset((transcript ?? meta).LastWriteTimeUtc, TimeSpan.Zero);
        var stamp = (meta.Length, meta.LastWriteTimeUtc);
        if (stamp == _metaStamp || meta.Length > MAX_META_BYTES)
        {
            return;
        }

        if (ReadMeta() is { } parsed)
        {
            Meta = parsed;
            _metaStamp = stamp;
        }
    }

    // only for children that made the cut: the first line's time, read once
    public void ReadStart()
    {
        if (!_startRead)
        {
            _startRead = true;
            StartedAt = FirstLine.Timestamp(transcriptPath);
        }
    }

    // only for working children that made the cut
    public void FollowActivity(FileInfo? transcript)
    {
        if (transcript is null)
        {
            return;
        }

        var stamp = (transcript.Length, transcript.LastWriteTimeUtc);
        if (stamp == _transcriptStamp)
        {
            return;
        }

        _transcriptStamp = stamp;
        _tail ??= new JsonlTail(transcriptPath, ACTIVITY_INITIAL_BYTES);
        _tail.ReadNew(raw =>
        {
            if (TranscriptLineParser.Parse(raw) is { ToolActivity: { } tool })
            {
                Activity = tool;
            }
        });
    }

    SubagentMeta? ReadMeta()
    {
        try
        {
            using var stream = new FileStream(metaPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[(int)Math.Min(stream.Length, MAX_META_BYTES)];
            stream.ReadExactly(buffer);
            return SubagentMeta.Parse(buffer);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
