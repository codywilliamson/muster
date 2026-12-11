using Muster.Sessions;
using Muster.Sessions.Grok;
using static Muster.Tests.Grok.GrokTestClock;

namespace Muster.Tests.Grok;

public class GrokPulseTests
{
    [Test]
    public async Task Pulse_counts_update_lines_per_minute_over_the_window()
    {
        using var dir = TempDir.Create();
        new GrokSessionDir(dir, "s1").Summary(Ago(TimeSpan.FromHours(1)))
            .UserMessage(Ago(TimeSpan.FromMinutes(45)), "too old to count")
            .UserMessage(Ago(200), "go")
            .AgentMessage(Ago(30), "a")
            .AgentMessage(Ago(20), "b")
            .Touch(Ago(20));

        var pulse = new GrokSessionSource(dir.Path, WINDOW).Scan(NOW).Sessions.Single().Pulse;

        await Assert.That(pulse.Count).IsEqualTo(SessionSnapshot.PULSE_MINUTES);
        await Assert.That(pulse[^1]).IsEqualTo(2);
        await Assert.That(pulse[^4]).IsEqualTo(1);
        await Assert.That(pulse.Sum()).IsEqualTo(3);
    }
}
