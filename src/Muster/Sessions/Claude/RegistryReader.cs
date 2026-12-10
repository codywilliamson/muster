namespace Muster.Sessions.Claude;

// lists sessions/*.json and re-reads a file only when its length or mtime changed
public sealed class RegistryReader(string directory)
{
    sealed record Cached(long Length, DateTime LastWriteUtc, RegistryEntry? Entry);

    readonly Dictionary<string, Cached> _cache = new(StringComparer.Ordinal);

    public IReadOnlyList<RegistryEntry> Read()
    {
        var entries = new List<RegistryEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(directory, "*.json").ToList();
        }
        catch (IOException)
        {
            _cache.Clear();
            return entries;
        }
        catch (UnauthorizedAccessException)
        {
            _cache.Clear();
            return entries;
        }

        foreach (var path in files)
        {
            var cached = Load(path);
            if (cached is null)
            {
                continue;
            }

            seen.Add(path);
            if (cached.Entry is not null)
            {
                entries.Add(cached.Entry);
            }
        }

        foreach (var gone in _cache.Keys.Where(path => !seen.Contains(path)).ToList())
        {
            _cache.Remove(gone);
        }

        return entries;
    }

    Cached? Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }

            if (_cache.TryGetValue(path, out var hit) && hit.Length == info.Length && hit.LastWriteUtc == info.LastWriteTimeUtc)
            {
                return hit;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var fresh = new Cached(bytes.Length, info.LastWriteTimeUtc, RegistryParser.Parse(bytes));
            _cache[path] = fresh;
            return fresh;
        }
        catch (IOException)
        {
            // locked or mid-write: keep what we had and try again next scan
            return _cache.GetValueOrDefault(path);
        }
        catch (UnauthorizedAccessException)
        {
            return _cache.GetValueOrDefault(path);
        }
    }
}
