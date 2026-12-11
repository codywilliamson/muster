using Microsoft.Data.Sqlite;
using Muster.Sessions;
using Muster.Sessions.Opencode;
using static Muster.Tests.Opencode.OpencodeTestClock;

namespace Muster.Tests.Opencode;

public class OpencodeScanTests
{
    static OpencodeSessionSource Source(TempDir dir) => new(dir.Path, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Missing_data_directory_gives_an_empty_list()
    {
        using var dir = TempDir.Create();

        await Assert.That(new OpencodeSessionSource(Path.Combine(dir.Path, "nope"), WINDOW, Owner.RUNNING).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Missing_db_does_not_create_one()
    {
        using var dir = TempDir.Create();

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
        await Assert.That(File.Exists(Path.Combine(dir.Path, "opencode.db"))).IsFalse();
    }

    [Test]
    public async Task File_that_is_not_a_database_gives_an_empty_list()
    {
        using var dir = TempDir.Create();
        dir.Write("opencode.db", "this is not sqlite, just text that is long enough to look like a file");

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Db_missing_a_session_column_gives_an_empty_list()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir, "CREATE TABLE session (id text PRIMARY KEY, directory text, title text, time_created integer, time_updated integer);");
        db.Run("INSERT INTO session VALUES ('s1', '/w', 't', 1, $a)", OpencodeDb.Ms(Ago(5)));

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }

    [Test]
    public async Task Db_missing_the_message_table_still_lists_the_session_idle()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir, "CREATE TABLE session (id text PRIMARY KEY, parent_id text, directory text, title text, time_created integer, time_updated integer);");
        db.Run("INSERT INTO session VALUES ('s1', NULL, '/w', 't', 1, $a)", OpencodeDb.Ms(Ago(5)));

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.Branch).IsNull();
    }

    [Test]
    public async Task Bad_json_in_a_message_row_drops_that_message_only()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.Assistant("s1", Ago(50), completed: Ago(40), model: "good-model");
        db.Message("s1", Ago(5), "{broken");

        var snapshot = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.Model).IsEqualTo("good-model");
        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Rows_added_between_scans_show_up()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(500));
        db.Assistant("s1", Ago(500), completed: Ago(490));
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Sessions.Single().State).IsEqualTo(SessionState.Idle);

        db.Session("s2", Ago(3));
        db.Assistant("s2", Ago(3), completed: null);
        db.Run("UPDATE session SET time_updated = $a WHERE id = 's1'", OpencodeDb.Ms(Ago(2)));
        db.User("s1", Ago(2));
        var after = source.Scan(NOW).Sessions.ToDictionary(s => s.Id);

        await Assert.That(after.Keys).IsEquivalentTo(["s1", "s2"]);
        await Assert.That(after["s1"].State).IsEqualTo(SessionState.Working);
        await Assert.That(after["s2"].State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Unchanged_db_returns_the_same_answer_without_querying_again()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.Assistant("s1", Ago(5), completed: Ago(4));
        var source = Source(dir);
        var first = source.Scan(NOW).Sessions;
        var stampBefore = new FileInfo(db.DbPath).LastWriteTimeUtc;

        // a read-only open that did not write leaves the file as it was, and a locked file would still answer from cache
        using var lockHolder = new SqliteConnection($"Data Source={db.DbPath};Pooling=False");
        lockHolder.Open();
        using var exclusive = lockHolder.CreateCommand();
        exclusive.CommandText = "BEGIN EXCLUSIVE";
        exclusive.ExecuteNonQuery();
        var second = source.Scan(NOW).Sessions;

        await Assert.That(second.Select(s => s.Id)).IsEquivalentTo(first.Select(s => s.Id));
        await Assert.That(second[0].State).IsEqualTo(first[0].State);
        await Assert.That(new FileInfo(db.DbPath).LastWriteTimeUtc).IsEqualTo(stampBefore);
    }

    [Test]
    public async Task Locked_db_keeps_the_last_good_result_after_a_change()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.Assistant("s1", Ago(5), completed: Ago(4));
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Sessions).Count().IsEqualTo(1);

        using var writer = new SqliteConnection($"Data Source={db.DbPath};Pooling=False");
        writer.Open();
        using var begin = writer.CreateCommand();
        begin.CommandText = "BEGIN EXCLUSIVE; INSERT INTO session (id, directory, title, time_created, time_updated) VALUES ('s2', '/w', 't', 1, " + OpencodeDb.Ms(Ago(1)) + ")";
        begin.ExecuteNonQuery();
        File.SetLastWriteTimeUtc(db.DbPath, DateTime.UtcNow.AddMinutes(1));

        await Assert.That(source.Scan(NOW).Sessions.Select(s => s.Id)).IsEquivalentTo(["s1"]);
    }

    [Test]
    public async Task Scan_never_writes_the_db()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        db.Assistant("s1", Ago(5), completed: null);
        var before = File.ReadAllBytes(db.DbPath);

        Source(dir).Scan(NOW);

        await Assert.That(File.ReadAllBytes(db.DbPath).SequenceEqual(before)).IsTrue();
    }
}
