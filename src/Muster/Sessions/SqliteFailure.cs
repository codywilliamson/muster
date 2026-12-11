using Microsoft.Data.Sqlite;

namespace Muster.Sessions;

// what a SqliteException means for a source: a moment (retry), a db we can't read (count it), or just not our schema
enum SqliteFailureKind
{
    Transient,
    Corrupt,
    Other,
}

static class SqliteFailure
{
    // sqlite primary codes: busy, locked, cantopen
    static readonly int[] TRANSIENT_CODES = [5, 6, 14];
    // corrupt, notadb
    static readonly int[] CORRUPT_CODES = [11, 26];
    const int PRIMARY_CODE_MASK = 0xFF;

    public static SqliteFailureKind Of(SqliteException error)
    {
        var code = error.SqliteErrorCode & PRIMARY_CODE_MASK;
        return TRANSIENT_CODES.Contains(code) ? SqliteFailureKind.Transient
            : CORRUPT_CODES.Contains(code) ? SqliteFailureKind.Corrupt
            : SqliteFailureKind.Other;
    }

    public static bool IsTransient(SqliteException error) => Of(error) == SqliteFailureKind.Transient;
}
