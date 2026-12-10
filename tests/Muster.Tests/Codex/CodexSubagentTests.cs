using Muster.Sessions;
using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexSubagentTests
{
    [Test]
    public async Task Child_threads_fold_into_the_parent_as_a_working_count()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(600), "parent").TaskStarted(Ago(500)).Touch(Ago(10));
        new RolloutFile(dir, Ago(590), "kid-busy", parentId: "parent").TaskStarted(Ago(580)).Touch(Ago(15));
        new RolloutFile(dir, Ago(590), "kid-busy-2", parentId: "parent").TaskStarted(Ago(580)).Touch(Ago(20));
        new RolloutFile(dir, Ago(590), "kid-done", parentId: "parent").TaskStarted(Ago(580)).TaskComplete(Ago(300)).Touch(Ago(300));
        new RolloutFile(dir, Ago(590), "kid-crashed", parentId: "parent").TaskStarted(Ago(TimeSpan.FromMinutes(30))).Touch(Ago(TimeSpan.FromMinutes(30)));

        var sessions = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW);

        await Assert.That(sessions).Count().IsEqualTo(1);
        await Assert.That(sessions[0].Id).IsEqualTo("parent");
        await Assert.That(sessions[0].Subagents).IsEqualTo(2);
    }

    [Test]
    public async Task Child_line_times_are_pruned_to_the_pulse_window_like_the_parent()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(7200), "parent").TaskStarted(Ago(7100)).Touch(Ago(10));
        new RolloutFile(dir, Ago(7200), "kid", parentId: "parent").TaskStarted(Ago(7100)).TaskStarted(Ago(30)).Touch(Ago(10));
        var source = new CodexSessionSource(dir.Path, WINDOW);

        source.Scan(NOW);

        var oldest = NOW.AddMinutes(-SessionSnapshot.PULSE_MINUTES).ToUnixTimeSeconds();
        var states = source.TrackedStates().ToList();
        await Assert.That(states).Count().IsEqualTo(2);
        foreach (var state in states)
        {
            await Assert.That(state.LineSeconds.All(seconds => seconds > oldest)).IsTrue();
        }
    }

    [Test]
    public async Task Parent_without_children_has_none()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(600), "parent").Touch(Ago(10));

        await Assert.That(new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Single().Subagents).IsEqualTo(0);
    }

    [Test]
    public async Task Replayed_parent_meta_inside_a_child_file_does_not_change_its_identity()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(600), "parent").TaskStarted(Ago(500)).Touch(Ago(10));
        var child = new RolloutFile(dir, Ago(590), "kid", parentId: "parent");
        child.Line(Ago(589), "session_meta", """{"id":"parent","cwd":"/work/demo-app"}""").TaskStarted(Ago(580)).Touch(Ago(15));

        var sessions = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW);

        await Assert.That(sessions.Select(s => s.Id)).IsEquivalentTo(["parent"]);
        await Assert.That(sessions[0].Subagents).IsEqualTo(1);
    }
}
