using Muster.Sessions;
using Muster.Sessions.Grok;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokSubagentTests
{
    static GrokSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    [Test]
    public async Task Subagent_sessions_are_children_of_their_parent_not_rows()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "parent").Summary(Ago(600)).UserMessage(Ago(300), "go").Touch(Ago(20));
        new GrokSessionDir(dir, "child-a").Summary(Ago(200), title: "Explore the repo", parentId: "parent", kind: "subagent")
            .UserMessage(Ago(200), "explore").ToolCall(Ago(20), "grep", """{"pattern":"Main"}""").Touch(Ago(20));
        new GrokSessionDir(dir, "child-b").Summary(Ago(200), title: "Write tests", parentId: "parent", kind: "subagent_fork")
            .UserMessage(Ago(200), "tests").TurnCompleted(Ago(100), "wrote them").Touch(Ago(100));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Id).IsEqualTo("parent");
        await Assert.That(session.Subagents).IsEqualTo(1);
        await Assert.That(session.Children.Select(c => c.Id)).IsEquivalentTo(["child-a", "child-b"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var working = session.Children[0];
        await Assert.That(working.State).IsEqualTo(SessionState.Working);
        await Assert.That(working.Title).IsEqualTo("Explore the repo");
        await Assert.That(working.Activity).IsEqualTo("grep: Main");
        await Assert.That(working.StartedAt).IsEqualTo(Ago(200));
        var done = session.Children[1];
        await Assert.That(done.State).IsEqualTo(SessionState.Idle);
        await Assert.That(done.Activity).IsNull();
    }

    [Test]
    public async Task Grandchildren_are_flattened_under_the_top_session()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "top").Summary(Ago(600)).Touch(Ago(20));
        new GrokSessionDir(dir, "mid").Summary(Ago(300), parentId: "top", kind: "subagent").Touch(Ago(20));
        new GrokSessionDir(dir, "leaf").Summary(Ago(200), parentId: "mid", kind: "subagent").Touch(Ago(20));

        var session = Source(dir).Scan(NOW).Sessions.Single();

        await Assert.That(session.Children.Select(c => c.Id)).IsEquivalentTo(["mid", "leaf"]);
    }

    [Test]
    public async Task User_fork_stays_its_own_row()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "origin").Summary(Ago(600)).Touch(Ago(60));
        new GrokSessionDir(dir, "forked").Summary(Ago(300), parentId: "origin", kind: "fork").Touch(Ago(30));

        var ids = Source(dir).Scan(NOW).Sessions.Select(s => s.Id).ToList();

        await Assert.That(ids).IsEquivalentTo(["origin", "forked"]);
    }

    [Test]
    public async Task Orphan_subagent_is_not_listed_as_a_top_level_session()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "orphan").Summary(Ago(300), parentId: "gone", kind: "subagent").Touch(Ago(30));

        await Assert.That(Source(dir).Scan(NOW).Sessions).IsEmpty();
    }
}
