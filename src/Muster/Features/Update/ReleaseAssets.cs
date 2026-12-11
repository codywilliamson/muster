using System.Net;

namespace Muster.Features.Update;

// names and urls that come out of the publish workflow's archive step
static class ReleaseAssets
{
    const string ZIP = ".zip";
    const string TAR_GZ = ".tar.gz";
    const string CHECKSUM_SUFFIX = ".sha256";

    static readonly Dictionary<string, string> ExtensionByRid = new()
    {
        ["win-x64"] = ZIP,
        ["linux-x64"] = TAR_GZ,
        ["osx-arm64"] = TAR_GZ,
    };

    public static string? ArchiveName(string rid, ReleaseVersion version) =>
        ExtensionByRid.TryGetValue(rid, out var extension) ? $"muster-{version}-{rid}{extension}" : null;

    public static string ChecksumName(string archiveName) => archiveName + CHECKSUM_SUFFIX;

    // https only. the test seam (MUSTER_RELEASES_URL set) also lets plain http through, on loopback only
    public static bool IsAllowedUrl(string url, bool testSeam)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return true;
        }

        return testSeam && uri.Scheme == Uri.UriSchemeHttp && IPAddress.TryParse(uri.Host, out var ip) && IPAddress.IsLoopback(ip);
    }
}
