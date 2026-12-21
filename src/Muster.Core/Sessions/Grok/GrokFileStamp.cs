namespace Muster.Sessions.Grok;

// length and write time of one file, to tell whether it changed since the last look
readonly record struct GrokFileStamp(long Length, DateTime WrittenUtc)
{
    public static readonly GrokFileStamp Missing = new(-1, DateTime.MinValue);

    public bool Exists => Length >= 0;

    public DateTimeOffset WrittenAt => new(WrittenUtc, TimeSpan.Zero);

    public static GrokFileStamp Of(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new GrokFileStamp(info.Length, info.LastWriteTimeUtc) : Missing;
        }
        catch (IOException)
        {
            return Missing;
        }
        catch (UnauthorizedAccessException)
        {
            return Missing;
        }
    }
}
