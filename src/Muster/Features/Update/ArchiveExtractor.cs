using System.Formats.Tar;
using System.IO.Compression;

namespace Muster.Features.Update;

// unpacks a release archive and returns the folder that holds its files: the archive's single top folder when it has one
static class ArchiveExtractor
{
    public static string Extract(string archivePath, string into)
    {
        Directory.CreateDirectory(into);
        if (archivePath.EndsWith(".zip", StringComparison.Ordinal))
        {
            ZipFile.ExtractToDirectory(archivePath, into);
        }
        else
        {
            using var file = File.OpenRead(archivePath);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gzip, into, overwriteFiles: false);
        }

        var folders = Directory.GetDirectories(into);
        return folders.Length == 1 && Directory.GetFiles(into).Length == 0 ? folders[0] : into;
    }

    public static IReadOnlyList<SwapItem> Plan(string root, string installDirectory) =>
        [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => new SwapItem(path, Path.Combine(installDirectory, Path.GetRelativePath(root, path))))];
}
