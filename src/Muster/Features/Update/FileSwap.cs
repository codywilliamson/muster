using Muster.Shared;

namespace Muster.Features.Update;

public sealed record SwapItem(string Source, string Destination);

// replaces files that may be running. windows lets a running exe or a loaded dll be renamed but not overwritten,
// so each existing file moves to <name>.old first and the new one takes its place. a failure undoes every step
static class FileSwap
{
    const string OLD = ".old";
    // the names muster itself ships, so cleanup never touches someone else's *.old in a shared bin dir
    static readonly string[] OwnStems = ["muster", "e_sqlite3", "libe_sqlite3"];

    public static void DeleteLeftovers(string directory)
    {
        foreach (var path in Directory.EnumerateFiles(directory, "*" + OLD))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (OwnStems.Any(stem => name.StartsWith(stem, StringComparison.Ordinal)))
            {
                TryDelete(path);
            }
        }
    }

    public static void Apply(IReadOnlyList<SwapItem> items)
    {
        var done = new List<(string Destination, bool HadOld)>();
        try
        {
            foreach (var item in items)
            {
                var old = item.Destination + OLD;
                Directory.CreateDirectory(Path.GetDirectoryName(item.Destination)!);
                TryDelete(old);
                var hadOld = File.Exists(item.Destination);
                if (hadOld)
                {
                    File.Move(item.Destination, old);
                }

                // recorded before the move, so a failed move still puts the old file back
                done.Add((item.Destination, hadOld));
                File.Move(item.Source, item.Destination);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var failed = RollBack(done);
            throw new MusterException(
                $"could not replace files ({e.Message}), rolled back" + (failed > 0 ? $" except {failed}" : ""),
                "try: close other muster processes and run muster update again");
        }
    }

    // returns how many files could not be put back
    static int RollBack(List<(string Destination, bool HadOld)> done)
    {
        var failed = 0;
        for (var i = done.Count - 1; i >= 0; i--)
        {
            var (destination, hadOld) = done[i];
            try
            {
                var old = destination + OLD;
                if (hadOld && File.Exists(old))
                {
                    // the new file may or may not have landed yet
                    File.Move(old, destination, overwrite: true);
                }
                else if (!hadOld && File.Exists(destination))
                {
                    File.Delete(destination);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failed++;
            }
        }

        return failed;
    }

    static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a running old exe can hold its .old copy, the next update tries again
        }
    }
}
