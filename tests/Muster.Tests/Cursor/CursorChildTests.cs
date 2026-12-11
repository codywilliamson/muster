using Muster.Sessions;
using Muster.Sessions.Cursor;
using static Muster.Tests.Cursor.CursorTestClock;

namespace Muster.Tests.Cursor;

public class CursorChildTests
{
    static IReadOnlyList<SessionSnapshot> Scan(Action<CursorUserData> arrange)
    {
        using var dir = TempDir.Create();
        var data = CursorUserData.Create(dir);
        arrange(data);
        return new CursorSessionSource(data.Root, WINDOW, Owner.RUNNING).Scan(NOW).Sessions;
    }

    [Test]
    public async Task Subagents_are_children_of_their_parent_not_sessions()
    {
        var snapshot = Scan(data =>
        {
            data.Add(new FakeComposer("p1", Ago(5)) { Status = "generating" });
            data.Add(new FakeComposer("k1", Ago(4))
            {
                Parent = "p1",
                Name = "explore the repo",
                Status = "generating",
                Bubbles = [FakeBubble.ToolCall("grep", """{"pattern":"TODO"}""")],
            });
            data.Add(new FakeComposer("k2", Ago(50)) { Parent = "p1", Name = null, SubagentType = "explore", Status = "completed" });
        }).Single();

        await Assert.That(snapshot.Id).IsEqualTo("p1");
        await Assert.That(snapshot.Subagents).IsEqualTo(1);
        await Assert.That(snapshot.Children.Select(c => c.Id)).IsEquivalentTo(["k1", "k2"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var working = snapshot.Children[0];
        await Assert.That(working.Title).IsEqualTo("explore the repo");
        await Assert.That(working.State).IsEqualTo(SessionState.Working);
        await Assert.That(working.Activity).IsEqualTo("grep: TODO");
        var done = snapshot.Children[1];
        await Assert.That(done.Title).IsEqualTo("explore");
        await Assert.That(done.State).IsEqualTo(SessionState.Idle);
        await Assert.That(done.Activity).IsNull();
    }

    [Test]
    public async Task Grandchildren_are_filed_under_the_top_session()
    {
        var snapshot = Scan(data =>
        {
            data.Add(new FakeComposer("p1", Ago(5)));
            data.Add(new FakeComposer("k1", Ago(4)) { Parent = "p1" });
            data.Add(new FakeComposer("g1", Ago(3)) { Parent = "k1" });
        }).Single();

        await Assert.That(snapshot.Children.Select(c => c.Id)).IsEquivalentTo(["k1", "g1"]);
    }

    [Test]
    public async Task Child_whose_parent_is_out_of_the_window_is_not_listed()
    {
        var snapshots = Scan(data => data.Add(new FakeComposer("k1", Ago(4)) { Parent = "gone" }));

        await Assert.That(snapshots).IsEmpty();
    }
}
