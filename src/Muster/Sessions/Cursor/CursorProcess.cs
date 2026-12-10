using System.ComponentModel;
using System.Diagnostics;

namespace Muster.Sessions.Cursor;

// is the cursor app running on this machine. asked only when the db changed, never on a quiet scan
static class CursorProcess
{
    // Cursor.exe on windows, Cursor on macos, cursor on linux
    static readonly string[] PROCESS_NAMES = ["Cursor", "cursor"];

    public static bool IsRunning()
    {
        foreach (var name in PROCESS_NAMES)
        {
            try
            {
                var found = Process.GetProcessesByName(name);
                var any = found.Length > 0;
                foreach (var process in found)
                {
                    process.Dispose();
                }

                if (any)
                {
                    return true;
                }
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // cannot tell: say not running, which reads immutable and so can never write
            }
        }

        return false;
    }
}
