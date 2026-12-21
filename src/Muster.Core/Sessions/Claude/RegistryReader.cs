namespace Muster.Sessions.Claude;

// lists sessions/*.json and re-reads a file only when its length or mtime changed
public sealed class RegistryReader(string directory, Func<string, IEnumerable<string>> listFiles)
{
    public RegistryReader(string directory)
        : this(directory, dir => Directory.EnumerateFiles(dir, "*.json"))
    {
    }

    sealed record Cached(long Length, DateTime LastWriteUtc, RegistryEntry? Entry, bool Unreadable = false);

    readonly Dictionary<string, Cached> _cache = new(StringComparer.Ordinal);

    // registry files found on the last Read that could not be read or parsed (a locked file is retried, not counted,
    // and neither is one written within the grace window, which may still be half written)
    public int Skipped { get; private set; }

    public IReadOnlyList<RegistryEntry> Read(DateTimeOffset now)
    {
        Skipped = 0;
        var entries = new List<RegistryEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<string> files;
        try
        {
            files = listFiles(directory).ToList();
        }
        catch (IOException)
        {
            _cache.Clear();
            return entries;
        }
        catch (UnauthorizedAccessException)
        {
            // the whole source would read as ok and empty, so say it lost something
            _cache.Clear();
            Skipped = 1;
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
            if (cached.Unreadable && !WriteGrace.IsRecent(cached.LastWriteUtc, now))
            {
                Skipped++;
            }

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
            var entry = RegistryParser.Parse(bytes, out var malformed);
            var fresh = new Cached(bytes.Length, info.LastWriteTimeUtc, entry, malformed);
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
            // not cached, so it is tried again and counted on every scan until it opens
            _cache.Remove(path);
            return new Cached(0, default, null, Unreadable: true);
        }
    }
}
