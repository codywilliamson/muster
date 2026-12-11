using Muster.Sessions;
using Muster.Sessions.Cursor;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

public class CursorStateTests
{
    static CursorSessionSource Source(CursorUserData data) => new(data.Root, WINDOW, Owner.RUNNING);

    static async Task<SessionSnapshot> One(FakeComposer composer)
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(composer);
        var snapshots = Source(data).Scan(NOW).Sessions;
        await Assert.That(snapshots.Count).IsEqualTo(1);
        return snapshots[0];
    }

    [Test]
    public async Task Generating_composer_is_working()
    {
        var snapshot = await One(new FakeComposer("c1", Ago(5)) { Status = "generating" });

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.Agent).IsEqualTo(AgentKind.Cursor);
        await Assert.That(snapshot.StateSince).IsEqualTo(Ago(5));
    }

    [Test]
    // a finished or abandoned run with no unfinishedRunAt stays idle. aborted with the marker still set is working (CursorRunMarkerTests)
    [Arguments("completed")]
    [Arguments("aborted")]
    [Arguments("none")]
    public async Task Finished_composer_is_idle_since_its_last_write(string status)
    {
        var snapshot = await One(new FakeComposer("c1", Ago(100)) { Status = status });

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
        await Assert.That(snapshot.StateSince).IsEqualTo(Ago(100));
    }

    [Test]
    public async Task Blocking_pending_action_needs_you()
    {
        var snapshot = await One(new FakeComposer("c1", Ago(30)) { Status = "generating", Blocking = true });

        await Assert.That(snapshot.State).IsEqualTo(SessionState.NeedsYou);
    }

    [Test]
    public async Task Generating_that_stopped_writing_long_ago_is_idle_not_working()
    {
        var crashed = Ago(CursorSnapshotBuilder.WORKING_STALE_AFTER + TimeSpan.FromMinutes(1));

        var snapshot = await One(new FakeComposer("c1", crashed) { Status = "generating" });

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Pending_approval_left_for_hours_is_idle()
    {
        var abandoned = Ago(CursorSnapshotBuilder.APPROVAL_STALE_AFTER + TimeSpan.FromMinutes(1));

        var snapshot = await One(new FakeComposer("c1", abandoned) { Status = "generating", Blocking = true });

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Idle);
    }

    [Test]
    public async Task Long_wait_for_approval_still_needs_you_past_the_working_cutoff()
    {
        var waiting = Ago(CursorSnapshotBuilder.WORKING_STALE_AFTER + TimeSpan.FromMinutes(5));

        var snapshot = await One(new FakeComposer("c1", waiting) { Status = "generating", Blocking = true });

        await Assert.That(snapshot.State).IsEqualTo(SessionState.NeedsYou);
    }

    [Test]
    public async Task Working_since_holds_while_the_turn_keeps_writing()
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        data.Add(new FakeComposer("c1", Ago(60)) { Status = "generating" });
        var source = Source(data);
        source.Scan(NOW);
        data.Run("DELETE FROM composerHeaders");
        data.Run("DELETE FROM cursorDiskKV");
        data.Add(new FakeComposer("c1", Ago(2)) { Status = "generating" });

        var snapshot = source.Scan(NOW).Sessions.Single();

        await Assert.That(snapshot.State).IsEqualTo(SessionState.Working);
        await Assert.That(snapshot.StateSince).IsEqualTo(Ago(60));
        await Assert.That(snapshot.LastActivityAt).IsEqualTo(Ago(2));
    }
}
