using Muster.Sessions;
using Muster.Sessions.Codex;
using static Muster.Tests.Codex.CodexTestClock;

namespace Muster.Tests.Codex;

public class CodexPulseTests
{
    [Test]
    public async Task Lines_land_in_per_minute_buckets_oldest_first()
    {
        using var dir = TempDir.Create();
        // the meta line is at -300s, so it lands in bucket 24
        new RolloutFile(dir, Ago(300), "s1")
            .Reasoning(Ago(10)).Reasoning(Ago(59))
            .Reasoning(Ago(61))
            .Reasoning(Ago(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(5)))
            .Reasoning(Ago(TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(30)))
            .Reasoning(Ago(TimeSpan.FromMinutes(31)))
            .Touch(Ago(10));

        var pulse = new CodexSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single().Pulse;

        await Assert.That(pulse.Count).IsEqualTo(SessionSnapshot.PULSE_MINUTES);
        await Assert.That(pulse[29]).IsEqualTo(2);
        await Assert.That(pulse[28]).IsEqualTo(1);
        await Assert.That(pulse[19]).IsEqualTo(1);
        await Assert.That(pulse[24]).IsEqualTo(1);
        await Assert.That(pulse[0]).IsEqualTo(1);
        await Assert.That(pulse.Sum()).IsEqualTo(6);
    }

    [Test]
    public async Task Buckets_slide_as_time_passes()
    {
        using var dir = TempDir.Create();
        new RolloutFile(dir, Ago(TimeSpan.FromMinutes(40)), "s1").Reasoning(Ago(30)).Touch(Ago(30));
        var source = new CodexSessionSource(dir.Path, WINDOW);

        await Assert.That(source.Scan(NOW).Sessions.Single().Pulse[29]).IsEqualTo(1);

        var later = source.Scan(NOW + TimeSpan.FromMinutes(5)).Sessions.Single().Pulse;

        await Assert.That(later[29]).IsEqualTo(0);
        await Assert.That(later[24]).IsEqualTo(1);
    }
}
