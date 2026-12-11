using Muster.Sessions;
using Muster.Sessions.Cursor;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

// the row shape seen live on a running subagent (issue 15): status aborted or none, unfinishedRunAt set,
// no lastUpdatedAt anywhere, and a conversationState that grows while it works
public class CursorRunMarkerTests
{
    static readonly TimeSpan CUTOFF = CursorSnapshotBuilder.WORKING_STALE_AFTER;

    static FakeComposer Subagent(int stateLength, string status = "aborted", bool marker = true) =>
        new("c1", Ago(TimeSpan.FromMinutes(15)))
        {
            Name = "Review test PR test",
            Status = status,
            NoUpdatedAt = true,
            HeaderUnfinishedRun = marker,
            DataUnfinishedRun = marker,
            StateLength = stateLength,
        };

    static void Reseed(CursorUserData data, FakeComposer composer)
    {
        data.Run("DELETE FROM composerHeaders");
        data.Run("DELETE FROM cursorDiskKV");
        data.Add(composer);
    }

    static CursorSessionSource Source(CursorUserData data) => new(data.Root, WINDOW, Owner.RUNNING);

    [Test]
    public async Task Marked_run_with_a_growing_conversation_is_working_at_fifteen_minutes_old()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013));
        var source = Source(data);
        source.Scan(NOW);

        var later = NOW + TimeSpan.FromMinutes(8);
        Reseed(data, Subagent(6505));
        var snapshot = source.Scan(later).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.StateSince).IsEqualTo(later);
        await Assert.That(snapshot.LastActivityAt).IsEqualTo(later);
    }

    [Test]
    public async Task Run_goes_idle_once_the_marker_clears()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013));
        var source = Source(data);
        source.Scan(NOW);
        Reseed(data, Subagent(6500));
        source.Scan(NOW + TimeSpan.FromSeconds(30));

        Reseed(data, Subagent(6817, marker: false));
        var snapshot = source.Scan(NOW + TimeSpan.FromMinutes(1)).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task Marker_in_either_the_header_or_composer_data_counts(bool inHeader, bool inData)
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013) with { HeaderUnfinishedRun = inHeader, DataUnfinishedRun = inData, Status = "none" });
        var source = Source(data);
        source.Scan(NOW);
        Reseed(data, Subagent(6200) with { HeaderUnfinishedRun = inHeader, DataUnfinishedRun = inData, Status = "none" });

        var snapshot = source.Scan(NOW + TimeSpan.FromSeconds(30)).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
    }

    [Test]
    public async Task Growth_restarts_the_cutoff()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013));
        var source = Source(data);
        source.Scan(NOW);
        var grew = NOW + TimeSpan.FromMinutes(9);
        Reseed(data, Subagent(6200));
        source.Scan(grew);

        var stillWorking = source.Scan(grew + CUTOFF - TimeSpan.FromSeconds(1)).Sessions.Single();
        var frozen = source.Scan(grew + CUTOFF + TimeSpan.FromSeconds(1)).Sessions.Single();

        await Assert.That(stillWorking.State).IsEqualTo(SessionState.Working);
        await Assert.That(frozen.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Unmarked_row_without_a_timestamp_stays_idle_at_its_creation_time()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013, marker: false));

        var snapshot = Source(data).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.LastActivityAt).IsEqualTo(Ago(TimeSpan.FromMinutes(15)));
    }

    [Test]
    public async Task Checkpoint_time_is_recency_when_there_is_no_last_update()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013) with { CheckpointAt = Ago(TimeSpan.FromMinutes(3)) });

        var snapshot = Source(data).Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.LastActivityAt).IsEqualTo(Ago(TimeSpan.FromMinutes(3)));
    }

    [Test]
    public async Task Restarted_source_never_reads_a_frozen_marked_run_as_fresh()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        var frozen = Subagent(6013) with { CheckpointAt = Ago(TimeSpan.FromHours(1)) };
        data.Add(frozen);
        var source = Source(data);

        var first = source.Scan(NOW).Sessions.Single();
        var second = source.Scan(NOW + TimeSpan.FromSeconds(30)).Sessions.Single();

        await Assert.That(first.State).IsEqualTo(SessionState.Idle);
        await Assert.That(first.Stale).IsTrue();
        await Assert.That(first.LastActivityAt).IsEqualTo(Ago(TimeSpan.FromHours(1)));
        await Assert.That(second.State).IsEqualTo(SessionState.Idle);
        await Assert.That(second.Stale).IsTrue();

        var grewAt = NOW + TimeSpan.FromMinutes(1);
        Reseed(data, frozen with { StateLength = 6400 });
        var grown = source.Scan(grewAt).Sessions.Single();

        await Assert.That(grown.State).IsEqualTo(SessionState.Working);
        await Assert.That(grown.Stale).IsFalse();
        await Assert.That(grown.LastActivityAt).IsEqualTo(grewAt);
    }

    [Test]
    public async Task Conversation_growth_is_a_pulse_event_when_there_is_no_bubble_list()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013));
        var source = Source(data);
        await Assert.That(source.Scan(NOW).Sessions.Single().Pulse.Sum()).IsEqualTo(0);

        Reseed(data, Subagent(6101));
        var snapshot = source.Scan(NOW + TimeSpan.FromSeconds(30)).Sessions.Single();

        await Assert.That(snapshot.Pulse.Sum()).IsEqualTo(1);
    }

    [Test]
    public async Task Parent_waiting_on_a_working_subagent_is_working_and_counts_it()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        var parent = Subagent(900) with { Id = "p1", Name = "parent" };
        var child = Subagent(6013) with { Id = "k1", Parent = "p1" };
        data.Add(parent);
        data.Add(child);
        var source = Source(data);
        source.Scan(NOW);

        // the parent's own conversation never moves, only the child's does, for longer than the cutoff
        var later = NOW + CUTOFF + TimeSpan.FromMinutes(1);
        data.Run("DELETE FROM composerHeaders WHERE composerId = 'k1'");
        data.Run("DELETE FROM cursorDiskKV WHERE key LIKE '%k1%'");
        data.Add(child with { StateLength = 6505 });
        var snapshot = source.Scan(later).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.Subagents).IsEqualTo(1);
        await Assert.That(snapshot.Children.Single().State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.LastActivityAt).IsEqualTo(later);
        await Assert.That(snapshot.StateSince).IsEqualTo(later);
    }

    [Test]
    public async Task Parent_with_a_finished_subagent_that_is_quiet_goes_idle()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(900) with { Id = "p1" });
        data.Add(Subagent(6013, marker: false) with { Id = "k1", Parent = "p1" });
        var source = Source(data);
        source.Scan(NOW);

        var snapshot = source.Scan(NOW + CUTOFF + TimeSpan.FromMinutes(1)).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.Subagents).IsEqualTo(0);
    }

    [Test]
    public async Task Marked_run_frozen_past_the_cutoff_is_idle_and_stale()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013));
        var source = Source(data);
        source.Scan(NOW);

        var snapshot = source.Scan(NOW + CUTOFF + TimeSpan.FromMinutes(1)).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.Stale).IsTrue();
    }

    [Test]
    public async Task Unmarked_aborted_composer_quiet_eleven_minutes_is_idle_not_stale()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(TimeSpan.FromMinutes(11))) { Status = "aborted" });

        var result = Source(data).Scan(NOW).Sessions.Single();

        await Assert.That(result.State).IsEqualTo(SessionState.Idle);
        await Assert.That(result.Stale).IsFalse();
    }

    [Test]
    public async Task Growing_marked_run_is_working_and_not_stale()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(Subagent(6013));
        var source = Source(data);
        source.Scan(NOW);
        Reseed(data, Subagent(6505));

        var snapshot = source.Scan(NOW + CUTOFF + TimeSpan.FromMinutes(1)).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.Stale).IsFalse();
    }

    [Test]
    public async Task Marked_growing_run_created_before_the_window_is_not_dropped()
    {
        var created = (NOW - TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();
        static CursorDetail Detail(long length) => new(null, false, null, null, null, 0, null, [], UnfinishedRun: true, StateLength: length);
        CursorComposer Composer(string id, string? parent, long length) => new(
            new CursorHeader(id, null, null, null, parent, created, created, false, null, true, false, false, null), Detail(length));
        var builder = new CursorSnapshotBuilder(new CursorWorkspaceFolders(Path.Combine(Path.GetTempPath(), "muster-no-such-dir")));
        builder.Build([Composer("p1", null, 900), Composer("k1", "p1", 6013)], NOW, WINDOW);

        var later = NOW + TimeSpan.FromMinutes(1);
        var snapshot = builder.Build([Composer("p1", null, 900), Composer("k1", "p1", 6200)], later, WINDOW).Single();

        await Assert.That(snapshot.Subagents).IsEqualTo(1);
        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
    }
}
