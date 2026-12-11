using Muster.Sessions.Claude;

namespace Muster.Tests.Claude;

public class ClaudeSkippedTests
{
    const string OTHER_SESSION = "11111111-aaaa-bbbb-cccc-000000000002";

    static string CorruptRegistry(ClaudeFixture fx, int pid = 999)
    {
        var path = Path.Combine(fx.Root, "sessions", $"{pid}.json");
        File.WriteAllText(path, "{\"pid\": 999, \"sessionId\": ");
        return path;
    }

    [Test]
    public async Task Corrupt_registry_file_is_skipped_and_the_good_one_still_lists()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        CorruptRegistry(fx);

        var result = fx.Source().Scan(ClaudeFixture.Now);

        await Assert.That(result.Sessions.Count).IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Bad_line_inside_a_good_transcript_is_not_a_skip()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Append(ClaudeFixture.UserPrompt("hello"));
        fx.Append("{not json at all");
        fx.AppendRaw("{\"type\":\"assistant\"");

        var result = fx.Source().Scan(ClaudeFixture.Now);

        await Assert.That(result.Sessions.Count).IsEqualTo(1);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Daemons_and_dead_processes_are_not_skips()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        fx.Registry(101, "busy", sessionId: OTHER_SESSION, alive: false);

        await Assert.That(fx.Source().Scan(ClaudeFixture.Now).Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Unchanged_corrupt_file_keeps_reporting_its_skip()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        CorruptRegistry(fx);
        var source = fx.Source();

        var first = source.Scan(ClaudeFixture.Now);
        var second = source.Scan(ClaudeFixture.Now.AddSeconds(1));

        await Assert.That(first.Skipped).IsEqualTo(1);
        await Assert.That(second.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Fixing_the_file_clears_the_skip()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        CorruptRegistry(fx);
        var source = fx.Source();
        source.Scan(ClaudeFixture.Now);

        fx.Registry(999, "idle", sessionId: OTHER_SESSION);
        var result = source.Scan(ClaudeFixture.Now.AddSeconds(1));

        await Assert.That(result.Sessions.Count).IsEqualTo(2);
        await Assert.That(result.Skipped).IsEqualTo(0);
    }

    static void WrittenAt(string path, DateTimeOffset at) => File.SetLastWriteTimeUtc(path, at.UtcDateTime);

    [Test]
    public async Task Truncated_registry_file_inside_the_grace_window_is_not_a_skip_until_the_window_passes()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        var path = CorruptRegistry(fx);
        WrittenAt(path, ClaudeFixture.Now.AddSeconds(-2));
        var source = fx.Source();

        var early = source.Scan(ClaudeFixture.Now);
        var later = source.Scan(ClaudeFixture.Now.AddSeconds(30));

        await Assert.That(early.Skipped).IsEqualTo(0);
        await Assert.That(later.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task Truncated_registry_file_past_the_grace_window_is_a_skip()
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        WrittenAt(CorruptRegistry(fx), ClaudeFixture.Now.AddSeconds(-30));

        await Assert.That(fx.Source().Scan(ClaudeFixture.Now).Skipped).IsEqualTo(1);
    }

    [Test]
    [Arguments("\n")]
    [Arguments("\r\n\r\n")]
    [Arguments("  \t\n  ")]
    public async Task Whitespace_only_registry_file_is_empty_not_malformed(string content)
    {
        using var fx = new ClaudeFixture();
        fx.Registry(100, "busy");
        var path = Path.Combine(fx.Root, "sessions", "7.json");
        File.WriteAllText(path, content);
        WrittenAt(path, ClaudeFixture.Now.AddMinutes(-5));

        await Assert.That(fx.Source().Scan(ClaudeFixture.Now).Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task Registry_dir_that_cannot_be_listed_is_one_skip_but_a_busy_one_is_not()
    {
        var denied = new RegistryReader("sessions", _ => throw new UnauthorizedAccessException());
        var busy = new RegistryReader("sessions", _ => throw new IOException("busy"));

        await Assert.That(denied.Read(ClaudeFixture.Now)).IsEmpty();
        await Assert.That(denied.Skipped).IsEqualTo(1);
        await Assert.That(busy.Read(ClaudeFixture.Now)).IsEmpty();
        await Assert.That(busy.Skipped).IsEqualTo(0);
    }
}
