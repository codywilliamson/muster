using System.Diagnostics;
using Muster.Sessions;

namespace Muster.Tests;

public class OwnerProcessTests
{
    [Test]
    public async Task Answer_is_reused_inside_the_cache_interval()
    {
        var elapsed = TimeSpan.Zero;
        var lookups = 0;
        var owner = new OwnerProcess(["demo"], _ => { lookups++; return true; }, () => elapsed);

        await Assert.That(owner.IsRunning()).IsTrue();
        elapsed = OwnerProcess.CACHE_FOR - TimeSpan.FromMilliseconds(1);
        await Assert.That(owner.IsRunning()).IsTrue();

        await Assert.That(lookups).IsEqualTo(1);
    }

    [Test]
    public async Task Answer_is_asked_again_once_the_interval_passes()
    {
        var elapsed = TimeSpan.Zero;
        var running = true;
        var owner = new OwnerProcess(["demo"], _ => running, () => elapsed);

        await Assert.That(owner.IsRunning()).IsTrue();
        running = false;
        elapsed = OwnerProcess.CACHE_FOR;

        await Assert.That(owner.IsRunning()).IsFalse();
    }

    [Test]
    public async Task Running_process_is_found_by_name_in_any_case()
    {
        var name = Process.GetCurrentProcess().ProcessName;

        await Assert.That(ProcessNames.AnyRunning([name.ToUpperInvariant()])).IsTrue();
        await Assert.That(ProcessNames.AnyRunning(["muster-none-a", name])).IsTrue();
        await Assert.That(ProcessNames.AnyRunning(["muster-none-a", "muster-none-b"])).IsFalse();
    }
}
