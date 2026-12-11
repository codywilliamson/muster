using Microsoft.Data.Sqlite;
using Muster.Sessions.Opencode;
using static Muster.Tests.Opencode.OpencodeTestClock;

namespace Muster.Tests.Opencode;

public class OpencodeSkippedTests
{
    const string GARBAGE = "this is not sqlite, just text that is long enough to look like a file";

    static OpencodeSessionSource Source(TempDir dir) => new(dir.Path, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Healthy_db_skips_nothing()
    {
        using var dir = TempDir.Create();
        OpencodeDb.Create(dir).Session("s1", Ago(5));

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions).Count().IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Corrupt_db_counts_as_one_skipped_and_stays_one_while_unchanged()
    {
        using var dir = TempDir.Create();
        dir.Write("opencode.db", GARBAGE);
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Fixing_the_db_clears_the_skipped_count()
    {
        using var dir = TempDir.Create();
        var path = dir.Write("opencode.db", GARBAGE);
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);

        File.Delete(path);
        OpencodeDb.Create(dir).Session("s1", Ago(5));
        var result = source.Scan(NOW);

        await Assert.That(result.Sessions).Count().IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Busy_db_is_not_a_skip_and_keeps_the_last_good_sessions()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        // both sidecars make the source open the db for real, so an exclusive lock blocks it
        File.WriteAllText(db.DbPath + "-wal", "");
        File.WriteAllText(db.DbPath + "-shm", "");
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Sessions).Count().IsEqualTo(1);

        using var writer = new SqliteConnection($"Data Source={db.DbPath};Pooling=False");
        writer.Open();
        using var begin = writer.CreateCommand();
        begin.CommandText = "BEGIN EXCLUSIVE";
        begin.ExecuteNonQuery();
        File.SetLastWriteTimeUtc(db.DbPath, DateTime.UtcNow.AddMinutes(1));
        var result = source.Scan(NOW);

        await Assert.That(result.Sessions).Count().IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Db_without_the_session_table_reads_as_empty_and_not_skipped()
    {
        using var dir = TempDir.Create();
        OpencodeDb.Create(dir, schema: "CREATE TABLE workspace (id text PRIMARY KEY, branch text);");

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions).IsEmpty();
        await Assert.That(result.Skipped).IsEqualTo(0);
    }
}
