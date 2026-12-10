using Muster.Sessions;

namespace Muster.Tests;

public class ChildListTests
{
    static (ChildSession, DateTimeOffset) Candidate(string id, SessionState state, int minutesAgo) =>
        (new ChildSession(id, $"child {id}", state, null, null), Sessions.T0.AddMinutes(-minutesAgo));

    [Test]
    public async Task Active_children_come_first_then_the_most_recent()
    {
        var list = ChildList.From([
            Candidate("old-idle", SessionState.Idle, 50),
            Candidate("new-idle", SessionState.Idle, 1),
            Candidate("working", SessionState.Working, 9),
            Candidate("asking", SessionState.NeedsYou, 20),
        ]);

        await Assert.That(list.Children.Select(c => c.Id)).IsEquivalentTo(
            ["working", "asking", "new-idle", "old-idle"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(list.Working).IsEqualTo(1);
    }

    [Test]
    public async Task Hundreds_of_finished_children_are_cut_to_the_cap_and_working_ones_survive()
    {
        var candidates = Enumerable.Range(0, 300).Select(i => Candidate($"done-{i:000}", SessionState.Idle, i)).ToList();
        candidates.Add(Candidate("busy", SessionState.Working, 500));

        var list = ChildList.From(candidates);

        await Assert.That(list.Children).Count().IsEqualTo(ChildList.MAX_CHILDREN);
        await Assert.That(list.Children[0].Id).IsEqualTo("busy");
        await Assert.That(list.Children[1].Id).IsEqualTo("done-000");
        await Assert.That(list.Working).IsEqualTo(1);
    }

    [Test]
    public async Task Working_counts_children_past_the_cap_too()
    {
        var list = ChildList.From(Enumerable.Range(0, ChildList.MAX_CHILDREN + 6).Select(i => Candidate($"w{i}", SessionState.Working, i)));

        await Assert.That(list.Children).Count().IsEqualTo(ChildList.MAX_CHILDREN);
        await Assert.That(list.Working).IsEqualTo(ChildList.MAX_CHILDREN + 6);
    }

    [Test]
    public async Task No_candidates_is_empty()
    {
        var list = ChildList.From([]);

        await Assert.That(list.Children).IsEmpty();
        await Assert.That(list.Working).IsEqualTo(0);
    }

    [Test]
    public async Task A_grandchild_files_under_the_top_of_its_chain()
    {
        var parentOf = new Dictionary<string, string?> { ["top"] = null, ["kid"] = "top", ["grandkid"] = "kid" };

        await Assert.That(ParentChain.Root("kid", parentOf)).IsEqualTo("top");
        await Assert.That(ParentChain.Root("top", parentOf)).IsEqualTo("top");
    }

    [Test]
    public async Task An_unknown_parent_is_its_own_root_and_a_cycle_stops()
    {
        var parentOf = new Dictionary<string, string?> { ["a"] = "b", ["b"] = "a" };

        await Assert.That(ParentChain.Root("gone", parentOf)).IsEqualTo("gone");
        await Assert.That(ParentChain.Root("a", parentOf)).IsNotNull();
    }
}
