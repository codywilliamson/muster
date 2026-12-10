namespace Muster.Sessions.Codex;

// rollouts live in sessions/YYYY/MM/DD. only the folders that can hold a file inside the window are listed
sealed class CodexRolloutFinder(string sessionsDirectory, TimeSpan activeWindow)
{
    const string ROLLOUT_PATTERN = "rollout-*.jsonl";
    // a session lives in the folder of the day it started, so look one day further back than the window
    const int EXTRA_DAYS_BACK = 1;
    // codex names the folder by the machine's local date, which is within a day of utc either way
    const int ZONE_SLACK_DAYS = 1;

    public IEnumerable<FileInfo> Find(DateTimeOffset now)
    {
        var utcDate = now.UtcDateTime.Date;
        var daysBack = (int)Math.Ceiling(activeWindow.TotalDays) + EXTRA_DAYS_BACK + ZONE_SLACK_DAYS;
        for (var offset = -ZONE_SLACK_DAYS; offset <= daysBack; offset++)
        {
            var day = utcDate.AddDays(-offset);
            var folder = Path.Combine(sessionsDirectory, day.ToString("yyyy"), day.ToString("MM"), day.ToString("dd"));
            foreach (var file in List(folder))
            {
                yield return file;
            }
        }
    }

    static List<FileInfo> List(string folder)
    {
        try
        {
            return [.. new DirectoryInfo(folder).EnumerateFiles(ROLLOUT_PATTERN)];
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
