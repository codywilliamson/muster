namespace Muster.Sessions.Cursor;

// reads the cursor ide's chats (composers) from its user-data dir: User/globalStorage/state.vscdb for the chats,
// User/workspaceStorage/<id>/workspace.json for their folders. read-only, and quiet while the db is unchanged
public sealed class CursorSessionSource : ISessionSource
{
    readonly string _databasePath;
    readonly TimeSpan _activeWindow;
    readonly CursorDatabase _database;
    readonly CursorSnapshotBuilder _builder;
    IReadOnlyDictionary<string, CursorComposer> _cache = new Dictionary<string, CursorComposer>();
    CursorFileStamp? _loadedStamp;
    int _skipped;

    // Cursor.exe on windows, Cursor on macos, cursor on linux
    public static readonly string[] OWNER_PROCESS_NAMES = ["Cursor"];

    // userDataDirectory: %APPDATA%\Cursor, ~/Library/Application Support/Cursor or ~/.config/Cursor.
    // ownerRunning says whether the app is up (see ReadOnlySqlite). production passes OwnerProcess.Named(OWNER_PROCESS_NAMES)
    public CursorSessionSource(string userDataDirectory, TimeSpan activeWindow, Func<bool> ownerRunning)
    {
        var user = Path.Combine(userDataDirectory, "User");
        _databasePath = Path.Combine(user, "globalStorage", "state.vscdb");
        _activeWindow = activeWindow;
        _database = new CursorDatabase(_databasePath, ownerRunning);
        _builder = new CursorSnapshotBuilder(new CursorWorkspaceFolders(Path.Combine(user, "workspaceStorage")));
    }

    public AgentKind Agent => AgentKind.Cursor;

    public ScanResult Scan(DateTimeOffset now)
    {
        var stamp = CursorFileStamp.Of(_databasePath);
        if (!stamp.DbExists)
        {
            _cache = new Dictionary<string, CursorComposer>();
            _loadedStamp = null;
            _skipped = 0;
            return new ScanResult([], Skipped: 0);
        }

        // the cutoff only moves forward, so an unchanged db never needs a second look for a later scan
        if (_loadedStamp != stamp)
        {
            var result = _database.Read((now - _activeWindow).ToUnixTimeMilliseconds(), _cache);
            switch (result.Status)
            {
                case CursorReadStatus.Ok:
                    _skipped = 0;
                    _cache = result.Composers.ToDictionary(c => c.Header.Id);
                    _loadedStamp = stamp;
                    break;
                case CursorReadStatus.Broken:
                    // a db that exists but won't open or parse is one lost source of sessions
                    _skipped = 1;
                    _cache = new Dictionary<string, CursorComposer>();
                    _loadedStamp = stamp;
                    break;
                // busy: keep the last good cache and skipped count, and look again next scan
            }
        }

        return new ScanResult(_builder.Build([.. _cache.Values], now, _activeWindow), Skipped: _skipped);
    }
}
