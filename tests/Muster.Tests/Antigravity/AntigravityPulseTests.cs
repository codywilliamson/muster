using Muster.Sessions;
using Muster.Sessions.Antigravity;
using static Muster.Tests.Antigravity.AntigravityTestClock;

namespace Muster.Tests.Antigravity;

public class AntigravityPulseTests
{
    [Test]
    public async Task First_sighting_adds_nothing()
    {
        using var dir = TempDir.Create();
        new SummaryDbFile(dir).Row("c1", Ago(10), steps: 50);

        var pulse = new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single().Pulse;

        await Assert.That(pulse.Count).IsEqualTo(SessionSnapshot.PULSE_MINUTES);
        await Assert.That(pulse.Sum()).IsEqualTo(0);
    }

    [Test]
    public async Task Step_growth_between_scans_lands_at_the_write_time()
    {
        using var dir = TempDir.Create();
        var db = new SummaryDbFile(dir).Row("c1", Ago(300), steps: 10);
        var source = new AntigravitySessionSource(dir.Path, WINDOW, Owner.RUNNING);
        source.Scan(Ago(290));

        db.Row("c1", Ago(150), steps: 13);
        source.Scan(Ago(140));
        db.Row("c1", Ago(20), steps: 15);

        var pulse = source.Scan(NOW).Sessions.Single().Pulse;

        await Assert.That(pulse[27]).IsEqualTo(3);
        await Assert.That(pulse[29]).IsEqualTo(2);
        await Assert.That(pulse.Sum()).IsEqualTo(5);
    }

    [Test]
    public async Task Buckets_slide_and_expire_as_time_passes()
    {
        var pulse = new AntigravityStepPulse();
        pulse.Observe(1, Ago(100));
        pulse.Observe(4, Ago(30));

        await Assert.That(pulse.Build(NOW)[29]).IsEqualTo(3);
        await Assert.That(pulse.Build(NOW + TimeSpan.FromMinutes(5))[24]).IsEqualTo(3);
        await Assert.That(pulse.Build(NOW + TimeSpan.FromMinutes(31)).Sum()).IsEqualTo(0);
    }

    [Test]
    public async Task Step_count_going_down_resets_without_events()
    {
        var pulse = new AntigravityStepPulse();
        pulse.Observe(40, Ago(100));
        pulse.Observe(2, Ago(50));
        pulse.Observe(3, Ago(10));

        await Assert.That(pulse.Build(NOW).Sum()).IsEqualTo(1);
    }
}
