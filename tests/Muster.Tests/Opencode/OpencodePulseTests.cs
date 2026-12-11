using Muster.Sessions;
using static Muster.Tests.Opencode.OpencodeTestClock;

namespace Muster.Tests.Opencode;

public class OpencodePulseTests
{
    [Test]
    public async Task Parts_are_bucketed_per_minute_oldest_first_ending_at_now()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        var reply = db.Assistant("s1", Ago(5), completed: Ago(4));
        db.TextPart("s1", reply, Ago(5), "now");
        db.TextPart("s1", reply, Ago(20), "now too");
        db.TextPart("s1", reply, Ago(90), "one minute back");
        db.TextPart("s1", reply, Ago(TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(30)), "oldest bucket");
        db.TextPart("s1", reply, Ago(TimeSpan.FromMinutes(31)), "outside");

        var pulse = new Muster.Sessions.Opencode.OpencodeSessionSource(dir.Path, WINDOW, Owner.RUNNING).Scan(NOW).Sessions.Single().Pulse;

        await Assert.That(pulse).Count().IsEqualTo(SessionSnapshot.PULSE_MINUTES);
        await Assert.That(pulse[SessionSnapshot.PULSE_MINUTES - 1]).IsEqualTo(2);
        await Assert.That(pulse[SessionSnapshot.PULSE_MINUTES - 2]).IsEqualTo(1);
        await Assert.That(pulse[0]).IsEqualTo(1);
        await Assert.That(pulse.Sum()).IsEqualTo(4);
    }

    [Test]
    public async Task Pulse_slides_with_now_while_the_db_is_unchanged()
    {
        using var dir = TempDir.Create();
        var db = OpencodeDb.Create(dir);
        db.Session("s1", Ago(5));
        var reply = db.Assistant("s1", Ago(5), completed: Ago(4));
        db.TextPart("s1", reply, Ago(5), "x");
        var source = new Muster.Sessions.Opencode.OpencodeSessionSource(dir.Path, WINDOW, Owner.RUNNING);

        var first = source.Scan(NOW).Sessions.Single().Pulse;
        var later = source.Scan(NOW + TimeSpan.FromMinutes(3)).Sessions.Single().Pulse;

        await Assert.That(first[SessionSnapshot.PULSE_MINUTES - 1]).IsEqualTo(1);
        await Assert.That(later[SessionSnapshot.PULSE_MINUTES - 4]).IsEqualTo(1);
    }
}
