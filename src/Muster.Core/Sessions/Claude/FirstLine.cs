namespace Muster.Sessions.Claude;

// the timestamp on a transcript's first line, from one bounded read at the start of the file
static class FirstLine
{
    const int MAX_BYTES = 64 * 1024;
    const byte NEWLINE = (byte)'\n';

    public static DateTimeOffset? Timestamp(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[(int)Math.Min(stream.Length, MAX_BYTES)];
            var filled = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            var head = buffer.AsSpan(0, filled);
            var end = head.IndexOf(NEWLINE);
            // a first line longer than the read, or still being written, has no time we can trust
            return end < 0 ? null : TranscriptLineParser.Parse(head[..end].TrimEnd((byte)'\r'))?.Timestamp;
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
