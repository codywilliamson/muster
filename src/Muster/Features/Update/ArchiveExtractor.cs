using System.Formats.Tar;
using System.IO.Compression;
using Muster.Shared;

namespace Muster.Features.Update;

// unpacks a release archive and returns the folder that holds its files: the archive's single top folder when it has one.
// entries are checked one by one instead of handing the archive to a bulk extract: only plain files and folders, only inside the target
static class ArchiveExtractor
{
    const string MANUAL = "try: download it by hand from https://github.com/codywilliamson/muster/releases/latest";
    const int UNIX_TYPE_MASK = 0xF000;
    const int UNIX_SYMLINK = 0xA000;
    const int UNIX_MODE_SHIFT = 16;

    public static string Extract(string archivePath, string into)
    {
        Directory.CreateDirectory(into);
        var root = Path.GetFullPath(into);
        if (archivePath.EndsWith(".zip", StringComparison.Ordinal))
        {
            ExtractZip(archivePath, root);
        }
        else
        {
            ExtractTar(archivePath, root);
        }

        var folders = Directory.GetDirectories(into);
        return folders.Length == 1 && Directory.GetFiles(into).Length == 0 ? folders[0] : into;
    }

    public static IReadOnlyList<SwapItem> Plan(string root, string installDirectory)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                throw Refuse($"the release archive has a link at '{Path.GetRelativePath(root, path)}'");
            }
        }

        return [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => new SwapItem(path, Path.Combine(installDirectory, Path.GetRelativePath(root, path))))];
    }

    static void ExtractZip(string archivePath, string root)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        foreach (var entry in zip.Entries)
        {
            var destination = Destination(root, entry.FullName);
            if (((entry.ExternalAttributes >> UNIX_MODE_SHIFT) & UNIX_TYPE_MASK) == UNIX_SYMLINK)
            {
                throw Refuse($"the release archive has a link entry '{entry.FullName}'");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: false);
        }
    }

    static void ExtractTar(string archivePath, string root)
    {
        using var file = File.OpenRead(archivePath);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is TarEntryType.GlobalExtendedAttributes)
            {
                continue;
            }

            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
            {
                throw Refuse($"the release archive has a link entry '{entry.Name}'");
            }

            var destination = Destination(root, entry.Name);
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(destination);
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile:
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: false);
                    break;
                default:
                    throw Refuse($"the release archive has an unsupported entry '{entry.Name}'");
            }
        }
    }

    // where an entry lands, and a refusal when that is anywhere but under the target
    static string Destination(string root, string name)
    {
        var inside = !Path.IsPathRooted(name) && !name.StartsWith('/') && !name.StartsWith('\\');
        var full = inside ? Path.GetFullPath(Path.Combine(root, name)) : "";
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!inside || !full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw Refuse($"the release archive has an entry outside its folder: '{name}'");
        }

        return full;
    }

    static MusterException Refuse(string message) => new($"{message}, refusing to install", MANUAL);
}
