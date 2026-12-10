using System.ComponentModel;
using System.Diagnostics;

namespace Muster.Features.Serve;

// hands the url to the os default browser and does not wait for it
public static class BrowserLauncher
{
    // returns false when nothing could be started, so the caller can say so instead of failing the server
    public static bool TryOpen(Uri url)
    {
        var info = OperatingSystem.IsWindows() ? new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }
            : OperatingSystem.IsMacOS() ? new ProcessStartInfo("open", [url.AbsoluteUri])
            : new ProcessStartInfo("xdg-open", [url.AbsoluteUri]);
        try
        {
            using var process = Process.Start(info);
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
