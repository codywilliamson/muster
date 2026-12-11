using Muster.Sessions.Antigravity;
using static Muster.Tests.Antigravity.AntigravityTestClock;

namespace Muster.Tests.Antigravity;

public class AntigravitySkippedTests
{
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
    public async Task Garbage_or_missing_db_is_not_counted_here()
    {
        using var dir = TempDir.Create();

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(0);
    }
}
