using System.Diagnostics;
using Muster.Sessions;

namespace Muster.Tests;

public class ProcessProbeTests
{
    static readonly DateTimeOffset REGISTERED = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Process_started_before_the_registry_entry_is_the_same_process()
    {
        await Assert.That(ProcessProbe.IsReused(REGISTERED.AddMinutes(-2), REGISTERED)).IsFalse();
    }

    [Test]
    public async Task Process_started_a_moment_after_is_still_the_same_process()
    {
        await Assert.That(ProcessProbe.IsReused(REGISTERED + ProcessProbe.START_TOLERANCE, REGISTERED)).IsFalse();
    }

    [Test]
    public async Task Process_started_well_after_the_registry_entry_reused_the_pid()
    {
        await Assert.That(ProcessProbe.IsReused(REGISTERED.AddHours(3), REGISTERED)).IsTrue();
    }

    [Test]
    public async Task Unknown_start_times_count_as_the_same_process()
    {
        await Assert.That(ProcessProbe.IsReused(null, REGISTERED)).IsFalse();
        await Assert.That(ProcessProbe.IsReused(REGISTERED.AddHours(3), null)).IsFalse();
    }

    [Test]
    public async Task This_process_is_alive_for_an_entry_written_after_it_started()
    {
        await Assert.That(ProcessProbe.IsAlive(Environment.ProcessId, DateTimeOffset.UtcNow)).IsTrue();
        await Assert.That(ProcessProbe.IsAlive(Environment.ProcessId, null)).IsTrue();
    }

    [Test]
    public async Task This_process_is_dead_for_an_entry_written_long_before_it_started()
    {
        using var self = Process.GetCurrentProcess();
        var started = new DateTimeOffset(self.StartTime.ToUniversalTime());

        await Assert.That(ProcessProbe.IsAlive(Environment.ProcessId, started.AddHours(-1))).IsFalse();
    }
}
