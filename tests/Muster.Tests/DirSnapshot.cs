using System.Security.Cryptography;

namespace Muster.Tests;

// every file under a root with a hash of its bytes and its mtime, so a new sidecar, a changed byte or a touched file all show
static class DirSnapshot
{
    public static List<string> Of(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => $"{Path.GetRelativePath(root, f)}:{File.GetLastWriteTimeUtc(f).Ticks}:{Convert.ToHexString(SHA256.HashData(ReadShared(f)))}")
            .ToList();

    // a held writer has the db open, so read past its share mode
    public static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
