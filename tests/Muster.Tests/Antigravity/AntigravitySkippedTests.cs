using Microsoft.Data.Sqlite;
using Muster.Sessions.Antigravity;
using static Muster.Tests.Antigravity.AntigravityTestClock;

namespace Muster.Tests.Antigravity;

public class AntigravitySkippedTests
{
    const string GARBAGE = "this is not sqlite, just text that is long enough to look like a file";

    static AntigravitySessionSource Source(TempDir dir) => new(dir.Path, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Row_without_an_id_next_to_a_good_one_counts_as_one_skipped()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES ('', '2026-03-10 11:59:00+00:00', '[]', '0001-01-01 00:00:00+00:00')");

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
        await Assert.That(result.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Row_with_an_unparseable_time_counts_as_skipped()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("""
            INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES
            ('junk', 'yesterday-ish', 'not json', 'nope'),
            ('junk2', 'also-junk', '[]', '0001-01-01 00:00:00+00:00')
            """);

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(2);
    }

    [Test]
    public async Task Never_run_and_blank_time_rows_are_not_skipped()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("""
            INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES
            ('never', '0001-01-01 00:00:00+00:00', '[]', '0001-01-01 00:00:00+00:00'),
            ('old', '1999-12-31 23:59:59+00:00', '[]', '0001-01-01 00:00:00+00:00'),
            ('blank', '', '[]', '0001-01-01 00:00:00+00:00')
            """);

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Unchanged_db_keeps_reporting_the_same_skipped_count()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES ('', '2026-03-10 11:59:00+00:00', '[]', '0001-01-01 00:00:00+00:00')");
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Fixing_the_row_clears_the_skipped_count()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES ('bad', 'yesterday-ish', '[]', 'nope')");
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);

        db.Row("bad", Ago(30));
        var result = source.Scan(NOW);

        await Assert.That(result.Sessions).Count().IsEqualTo(2);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Missing_db_is_not_counted()
    {
        using var dir = TempDir.Create();

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Corrupt_db_counts_as_one_skipped_and_stays_one_while_unchanged()
    {
        using var dir = TempDir.Create();
        dir.Write("conversation_summaries.db", GARBAGE);
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Db_without_the_table_reads_as_empty_and_not_skipped()
    {
        using var dir = TempDir.Create();
        var path = dir.Write("conversation_summaries.db", "");
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE other (id text)";
            command.ExecuteNonQuery();
        }

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions).IsEmpty();
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Busy_db_is_not_a_skip_and_keeps_the_last_good_rows_and_count()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES ('', '2026-03-10 11:59:00+00:00', '[]', '0001-01-01 00:00:00+00:00')");
        // a rollback-journal db, so an exclusive lock blocks readers. both sidecars make the source open it for real
        db.Execute("PRAGMA journal_mode=DELETE");
        File.WriteAllText(db.FullPath + "-wal", "");
        File.WriteAllText(db.FullPath + "-shm", "");
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);

        using var writer = new SqliteConnection(db.ConnectionString);
        writer.Open();
        using var begin = writer.CreateCommand();
        begin.CommandText = "BEGIN EXCLUSIVE";
        begin.ExecuteNonQuery();
        File.SetLastWriteTimeUtc(db.FullPath, DateTime.UtcNow.AddMinutes(1));
        var result = source.Scan(NOW);

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
        await Assert.That(result.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Fixing_a_corrupt_db_clears_the_skipped_count()
    {
        using var dir = TempDir.Create();
        var path = dir.Write("conversation_summaries.db", GARBAGE);
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);

        File.Delete(path);
        new SummaryDbFile(dir).Row("good", Ago(60));
        var result = source.Scan(NOW);

        await Assert.That(result.Sessions).Count().IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }
}
