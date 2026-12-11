using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexSkippedTests
{
    static CodexSessionSource Source(TempDir dir) => new(dir.Path, WINDOW);

    // a rollout in the right date folder whose first line is not a session_meta
    static string CorruptRollout(TempDir dir, string id = "bad")
    {
        var day = NOW.UtcDateTime;
        var path = Path.Combine(dir.Path, "sessions", day.ToString("yyyy"), day.ToString("MM"), day.ToString("dd"), $"rollout-{day:yyyy-MM-dd'T'HH-mm-ss}-{id}.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"timestamp\": garbage\nnot json either\n");
        File.SetLastWriteTimeUtc(path, Ago(30).UtcDateTime);
        return path;
    }

    static string GoodRolloutText(string id)
    {
        using var scratch = TempDir.Create();
        return File.ReadAllText(new RolloutFile(scratch, NOW, id).FullPath);
    }

    [Test]
    public async Task Corrupt_rollout_is_skipped_and_the_good_one_still_lists()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "good").TaskStarted(Ago(60)).Touch(Ago(60));
        CorruptRollout(dir);

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
        await Assert.That(result.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Bad_line_inside_a_good_rollout_is_not_a_skip()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "good").TaskStarted(Ago(60)).Raw("{not json").Raw("{\"half\":", newline: false).Touch(Ago(30));

        var result = Source(dir).Scan(NOW);

        await Assert.That(result.Sessions.Count).IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Empty_or_half_written_first_line_is_not_a_skip()
    {
        using var dir = TempDir.Create();
        var empty = CorruptRollout(dir, "empty");
        File.WriteAllText(empty, "");
        File.SetLastWriteTimeUtc(empty, Ago(30).UtcDateTime);
        var half = CorruptRollout(dir, "half");
        File.WriteAllText(half, "{\"timestamp\":\"2026-03-10T11:00:00Z\",\"type\":\"session_me");
        File.SetLastWriteTimeUtc(half, Ago(30).UtcDateTime);

        await Assert.That(Source(dir).Scan(NOW).Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Unchanged_corrupt_rollout_keeps_reporting_its_skip()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "good").Touch(Ago(60));
        CorruptRollout(dir);
        var source = Source(dir);

        var first = source.Scan(NOW);
        var second = source.Scan(NOW.AddSeconds(1));

        await Assert.That(first.Skipped).IsEqualTo(1);
        await Assert.That(second.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Fixing_the_rollout_clears_the_skip()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(3600), "good").Touch(Ago(60));
        var bad = CorruptRollout(dir);
        var source = Source(dir);
        source.Scan(NOW);

        File.WriteAllText(bad, GoodRolloutText("fixed"));
        File.SetLastWriteTimeUtc(bad, Ago(20).UtcDateTime);
        var result = source.Scan(NOW.AddSeconds(1));

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["fixed", "good"]);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Rollout_without_a_session_meta_inside_the_grace_window_is_not_a_skip_until_the_window_passes()
    {
        using var dir = TempDir.Create();
        var path = CorruptRollout(dir);
        File.SetLastWriteTimeUtc(path, Ago(2).UtcDateTime);
        var source = Source(dir);

        var early = source.Scan(NOW);
        var later = source.Scan(NOW.AddSeconds(30));

        await Assert.That(early.Skipped).IsEqualTo(0);
        await Assert.That(later.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Locked_rollout_keeps_the_previous_skip_and_is_retried_when_it_opens()
    {
        using var dir = TempDir.Create();
        var bad = CorruptRollout(dir);
        var source = Source(dir);
        await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(1);

        File.AppendAllText(bad, "{\"more\":1}\n");
        File.SetLastWriteTimeUtc(bad, Ago(20).UtcDateTime);
        using (new FileStream(bad, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.That(source.Scan(NOW.AddSeconds(1)).Skipped).IsEqualTo(1);
        }

        File.WriteAllText(bad, GoodRolloutText("fixed"));
        File.SetLastWriteTimeUtc(bad, Ago(10).UtcDateTime);
        var result = source.Scan(NOW.AddSeconds(2));

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["fixed"]);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Locked_good_rollout_is_not_a_skip_and_lists_once_it_opens()
    {
        using var dir = TempDir.Create();
        var good = new RolloutFile(dir, Ago(3600), "good").TaskStarted(Ago(60)).Touch(Ago(60));
        var source = Source(dir);
        using (new FileStream(good.FullPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.That(source.Scan(NOW).Skipped).IsEqualTo(0);
        }

        var result = source.Scan(NOW.AddSeconds(1));

        await Assert.That(result.Sessions.Select(s => s.Id)).IsEquivalentTo(["good"]);
    }
}
