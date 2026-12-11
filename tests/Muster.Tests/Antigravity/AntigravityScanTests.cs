using Microsoft.Data.Sqlite;
using Muster.Sessions;
using Muster.Sessions.Antigravity;
using static Muster.Tests.Antigravity.AntigravityTestClock;

namespace Muster.Tests.Antigravity;

public class AntigravityScanTests
{
    static AntigravitySessionSource Source(TempDir dir) => new(dir.Path, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Missing_directory_gives_an_empty_list()
    {
        using var dir = TempDir.Create();

        await Assert.That(new AntigravitySessionSource(Path.Combine(dir.Path, "nope"), WINDOW, Owner.RUNNING).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Garbage_db_file_gives_an_empty_list()
    {
        using var dir = TempDir.Create();
        dir.Write("conversation_summaries.db", "this is not a sqlite database, just some text that goes on for a while");
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Sessions).IsEmpty();
        await Assert.That(source.Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Db_without_the_table_gives_an_empty_list()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Execute("DROP TABLE conversation_summaries; CREATE TABLE other (x text)");

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Table_with_only_the_core_columns_still_lists_sessions()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir);
        db.Execute("""
            DROP TABLE conversation_summaries;
            CREATE TABLE conversation_summaries (conversation_id text, last_modified_time datetime);
            INSERT INTO conversation_summaries VALUES ('c1', '2026-03-10 11:58:00+00:00');
            """);

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Id).IsEqualTo("c1");
        await Assert.That(session.Title).IsEqualTo("");
        await Assert.That(session.Project).IsEqualTo(AntigravitySessionSource.NO_WORKSPACE_PROJECT);
        await Assert.That(session.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Rows_with_bad_times_or_no_id_are_skipped()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("good", Ago(60));
        db.Execute("""
            INSERT INTO conversation_summaries (conversation_id, last_modified_time, workspace_uris, last_user_input_time) VALUES
            ('never', '0001-01-01 00:00:00+00:00', '[]', '0001-01-01 00:00:00+00:00'),
            ('junk', 'yesterday-ish', 'not json', 'nope'),
            ('', '2026-03-10 11:59:00+00:00', '[]', '0001-01-01 00:00:00+00:00')
            """);

        var ids = Source(dir).Scan(NOW).Sessions.Select(s => s.Id).ToList();

        await Assert.That(ids).IsEquivalentTo(["good"]);
    }

    [Test]
    public async Task Conversations_outside_the_active_window_are_not_listed()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("fresh", Ago(60)).Row("stale", Ago(TimeSpan.FromHours(7)));

        await Assert.That(Source(dir).Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["fresh"]);
    }

    [Test]
    public async Task Sessions_are_ordered_newest_activity_first()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("older", Ago(600)).Row("newer", Ago(60));

        await Assert.That(string.Join(",", Source(dir).Scan(NOW).Sessions.Select(s => s.Id))).IsEqualTo("newer,older");
    }

    [Test]
    public async Task Changes_are_picked_up_on_the_next_scan()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("c1", Ago(30), SummaryDbFile.RUNNING);
        var source = Source(dir);

        await Assert.That(source.Scan(Ago(20)).Sessions.Single().State).IsEqualTo(SessionState.Working);

        db.Row("c1", Ago(10)).Row("c2", Ago(10), title: "Second one");
        var after = source.Scan(Ago(5)).Sessions;

        await Assert.That(after.Select(s => s.State)).IsEquivalentTo([SessionState.Idle, SessionState.Idle]);
        await Assert.That(after.Select(s => s.Title)).Contains("Second one");
    }

    [Test]
    public async Task Untouched_db_is_not_requeried()
    {
        using var dir = TempDir.Create();
        var other = TempDir.Create();
        try
        {
            // same size, different content: copied over with the old mtime, a re-query would show "bbbb"
            var db = new SummaryDbFile(dir).Row("c1", Ago(60), title: "aaaa");
            var swap = new SummaryDbFile(other).Row("c1", Ago(60), title: "bbbb");
            var source = Source(dir);

            await Assert.That(source.Scan(NOW).Sessions.Single().Title).IsEqualTo("aaaa");

            var writtenAt = File.GetLastWriteTimeUtc(db.FullPath);
            await Assert.That(new FileInfo(swap.FullPath).Length).IsEqualTo(new FileInfo(db.FullPath).Length);
            File.Copy(swap.FullPath, db.FullPath, overwrite: true);
            File.SetLastWriteTimeUtc(db.FullPath, writtenAt);

            await Assert.That(source.Scan(NOW).Sessions.Single().Title).IsEqualTo("aaaa");

            File.SetLastWriteTimeUtc(db.FullPath, writtenAt.AddSeconds(1));

            await Assert.That(source.Scan(NOW).Sessions.Single().Title).IsEqualTo("bbbb");
        }
        finally
        {
            other.Dispose();
        }
    }

    [Test]
    public async Task Reading_a_checkpointed_db_creates_no_sidecar_files()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("c1", Ago(60));
        await Assert.That(File.Exists(db.FullPath + "-wal")).IsFalse();

        Source(dir).Scan(NOW);

        await Assert.That(Directory.GetFiles(dir.Path).Select(f => Path.GetFileName(f)!)).IsEquivalentTo(["conversation_summaries.db"]);
    }

    [Test]
    public async Task Rows_still_in_an_open_wal_are_read()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir);
        // a held connection keeps the wal alive, like antigravity does while it runs
        using var holder = new SqliteConnection(db.ConnectionString);
        holder.Open();
        using (var touch = holder.CreateCommand())
        {
            touch.CommandText = "SELECT count(*) FROM conversation_summaries";
            touch.ExecuteScalar();
        }

        db.Row("c1", Ago(5), SummaryDbFile.RUNNING);
        await Assert.That(File.Exists(db.FullPath + "-wal")).IsTrue();

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Deleted_db_empties_the_list()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("c1", Ago(60));
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Sessions).Count().IsEqualTo(1);

        File.Delete(db.FullPath);

        await Assert.That(source.Scan(NOW).Sessions).IsEmpty();
    }
}
