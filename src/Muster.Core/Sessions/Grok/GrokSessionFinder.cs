namespace Muster.Sessions.Grok;

// session dirs live at sessions/<url-encoded cwd>/<session id>/. grok rewrites summary.json by
// temp file + rename on every persisted update, so the session dir's own write time follows activity
// and comes free with the listing: only dirs touched inside the window are handed back
sealed class GrokSessionFinder(string sessionsDirectory, TimeSpan activeWindow)
{
    public List<string> Find(DateTimeOffset now)
    {
        var cutoff = (now - activeWindow).UtcDateTime;
        var found = new List<string>();
        foreach (var cwdDirectory in List(new DirectoryInfo(sessionsDirectory)))
        {
            foreach (var sessionDirectory in List(cwdDirectory))
            {
                if (sessionDirectory.LastWriteTimeUtc >= cutoff)
                {
                    found.Add(sessionDirectory.FullName);
                }
            }
        }

        return found;
    }

    static List<DirectoryInfo> List(DirectoryInfo folder)
    {
        try
        {
            return [.. folder.EnumerateDirectories()];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }
}
