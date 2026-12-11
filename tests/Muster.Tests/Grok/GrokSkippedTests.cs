using Muster.Sessions.Grok;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokSkippedTests
{
    static GrokSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    static void Corrupt(GrokSessionDir session, string text = "{ not json") =>
        File.WriteAllText(Path.Combine(session.FullPath, "summary.json"), text);

    [Test]
    public async Task Corrupt_summary_next_to_a_good_session_counts_as_one_skipped()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "good").Summary(Ago(300)).Touch(Ago(60));
        Corrupt(new GrokSessionDir(dir, "bad").Summary(Ago(300)));
        new GrokSessionDir(dir, "bad").Touch(Ago(60));

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
        await Assert.That(result.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Summary_without_a_session_id_counts_as_skipped()
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "bad").Summary(Ago(300));
        Corrupt(session, """{"info":{"cwd":"/work"}}""");
        session.Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Dir_without_a_summary_is_not_a_skip()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "nosummary").UserMessage(Ago(60), "go").Touch(Ago(60));

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Summary_held_open_without_sharing_is_not_a_skip()
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "locked").Summary(Ago(300)).Touch(Ago(60));
        using var hold = new FileStream(Path.Combine(session.FullPath, "summary.json"), FileMode.Open, FileAccess.Read, FileShare.None);

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Unchanged_corrupt_summary_keeps_the_same_count_and_fixing_it_clears_it()
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "bad").Summary(Ago(300));
        Corrupt(session);
        session.Touch(Ago(60));
        var source = Source(dir);

        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);

        session.Summary(Ago(300)).Touch(Ago(30));
        var fixedResult = source.Scan(NOW);

        await Assert.That(fixedResult.Sessions.Select(s => s.Id)).IsEquivalentTo(["bad"]);
        await Assert.That(fixedResult.Skipped).IsEqualTo(0);
    }

    [Test]
    [Arguments("{ not json")]
    [Arguments("""{"info":{"cwd":"/work"}}""")]
    [Arguments("\n\n")]
    public async Task Unparseable_summary_inside_the_grace_window_is_not_a_skip_until_the_window_passes(string text)
    {
        using var dir = TempDir.Create();
        var session = new GrokSessionDir(dir, "bad").Summary(Ago(300));
        session.Touch(Ago(60));
        Corrupt(session, text);
        File.SetLastWriteTimeUtc(Path.Combine(session.FullPath, "summary.json"), Ago(2).UtcDateTime);
        var source = Source(dir);

        var early = source.Scan(NOW);
        var later = source.Scan(NOW.AddSeconds(30));

        await Assert.That(early.Skipped).IsEqualTo(0);
        await Assert.That(later.Skipped).IsEqualTo(1);
    }
}
