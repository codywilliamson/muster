using System.ComponentModel;
using System.Diagnostics;

namespace Muster.Sessions;

// is any process with one of these names running, compared without case (Cursor.exe on windows, cursor on linux).
// one listing of the process table per call, however many names
public static class ProcessNames
{
    public static bool AnyRunning(IReadOnlyList<string> names)
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // cannot tell: say not running, which reads immutable and so can never write
            return false;
        }

        var found = false;
        foreach (var process in processes)
        {
            found = found || Matches(process, names);
            process.Dispose();
        }

        return found;
    }

    static bool Matches(Process process, IReadOnlyList<string> names)
    {
        try
        {
            var name = process.ProcessName;
            return names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // it exited while we looked
            return false;
        }
    }
}
