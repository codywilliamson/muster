using System.ComponentModel;
using System.Diagnostics;

namespace Muster.Sessions;

public static class ProcessProbe
{
    // an agent's process starts before it writes its registry stamp, so a process that started
    // later than the stamp is a new one that got the dead agent's pid. the slack covers clock nudges
    public static readonly TimeSpan START_TOLERANCE = TimeSpan.FromSeconds(30);

    // registeredAt is when the agent wrote its registry entry; null skips the pid reuse check
    public static bool IsAlive(int pid, DateTimeOffset? registeredAt)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited && !IsReused(StartOf(process), registeredAt);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            // it exists but we may not look at it, which still means alive
            return true;
        }
    }

    // unknown on either side means we cannot tell, so it counts as the same process
    public static bool IsReused(DateTimeOffset? processStart, DateTimeOffset? registeredAt) =>
        processStart is { } start && registeredAt is { } registered && start > registered + START_TOLERANCE;

    static DateTimeOffset? StartOf(Process process)
    {
        try
        {
            return new DateTimeOffset(process.StartTime.ToUniversalTime());
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
