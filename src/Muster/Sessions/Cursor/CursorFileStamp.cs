namespace Muster.Sessions.Cursor;

// length and mtime of the db and its wal: if neither moved, nothing was written
readonly record struct CursorFileStamp(long DbLength, long DbTicks, long WalLength, long WalTicks)
{
    const string WAL_SUFFIX = "-wal";

    public static CursorFileStamp Of(string dbPath)
    {
        var (dbLength, dbTicks) = Stat(dbPath);
        var (walLength, walTicks) = Stat(dbPath + WAL_SUFFIX);
        return new CursorFileStamp(dbLength, dbTicks, walLength, walTicks);
    }

    public bool DbExists => DbLength >= 0;

    static (long Length, long Ticks) Stat(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc.Ticks) : (-1, 0);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (-1, 0);
        }
    }
}
