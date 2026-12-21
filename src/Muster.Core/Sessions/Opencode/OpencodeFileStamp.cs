namespace Muster.Sessions.Opencode;

// length and mtime of the db and its wal: if neither moved, nothing was written
readonly record struct OpencodeFileStamp(long DbLength, long DbTicks, long WalLength, long WalTicks)
{
    public static OpencodeFileStamp Of(string dbPath)
    {
        var (dbLength, dbTicks) = Stat(dbPath);
        var (walLength, walTicks) = Stat(dbPath + "-wal");
        return new OpencodeFileStamp(dbLength, dbTicks, walLength, walTicks);
    }

    public bool DbExists => DbLength >= 0;

    static (long Length, long Ticks) Stat(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc.Ticks) : (-1, 0);
        }
        catch (IOException)
        {
            return (-1, 0);
        }
        catch (UnauthorizedAccessException)
        {
            return (-1, 0);
        }
    }
}
