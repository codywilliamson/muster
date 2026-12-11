namespace Muster.Sessions.Opencode;

// reads opencode's sqlite db under its data directory. read-only
public sealed class OpencodeSessionSource : ISessionSource
{
    const string DATABASE_FILE = "opencode.db";

    readonly string _databasePath;
    readonly TimeSpan _activeWindow;
    readonly OpencodeDatabase _database;
    IReadOnlyDictionary<string, OpencodeSessionData> _cache = new Dictionary<string, OpencodeSessionData>();
    OpencodeFileStamp? _loadedStamp;

    // opencode is one compiled binary named opencode on every os, also when installed through npm or bun
    public static readonly string[] OWNER_PROCESS_NAMES = ["opencode"];

    // ownerRunning says whether opencode is up (see ReadOnlySqlite). production passes OwnerProcess.Named(OWNER_PROCESS_NAMES)
    public OpencodeSessionSource(string dataDirectory, TimeSpan activeWindow, Func<bool> ownerRunning)
    {
        _databasePath = Path.Combine(dataDirectory, DATABASE_FILE);
        _activeWindow = activeWindow;
        _database = new OpencodeDatabase(_databasePath, ownerRunning);
    }

    public AgentKind Agent => AgentKind.Opencode;

    public ScanResult Scan(DateTimeOffset now)
    {
        var stamp = OpencodeFileStamp.Of(_databasePath);
        if (!stamp.DbExists)
        {
            _cache = new Dictionary<string, OpencodeSessionData>();
            _loadedStamp = null;
            return new ScanResult([], Skipped: 0);
        }

        if (_loadedStamp != stamp)
        {
            var result = _database.Read(now, _activeWindow, _cache);
            switch (result.Status)
            {
                case OpencodeReadStatus.Ok:
                    _cache = result.Sessions.ToDictionary(s => s.Row.Id);
                    _loadedStamp = stamp;
                    break;
                case OpencodeReadStatus.Broken:
                    _cache = new Dictionary<string, OpencodeSessionData>();
                    _loadedStamp = stamp;
                    break;
                // busy: keep the last good cache and look again next scan
            }
        }

        return new ScanResult(OpencodeSnapshotBuilder.Build([.. _cache.Values], now, _activeWindow), Skipped: 0);
    }
}
