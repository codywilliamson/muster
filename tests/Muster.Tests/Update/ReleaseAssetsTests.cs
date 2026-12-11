using Muster.Features.Update;

namespace Muster.Tests.Update;

public class ReleaseAssetsTests
{
    static readonly ReleaseVersion V152 = ReleaseVersion.Parse("1.5.2")!.Value;

    [Test]
    [Arguments("win-x64", "muster-1.5.2-win-x64.zip")]
    [Arguments("linux-x64", "muster-1.5.2-linux-x64.tar.gz")]
    [Arguments("osx-arm64", "muster-1.5.2-osx-arm64.tar.gz")]
    public async Task ArchiveName_matches_the_publish_workflow(string rid, string expected)
    {
        await Assert.That(ReleaseAssets.ArchiveName(rid, V152)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("linux-arm64")]
    [Arguments("osx-x64")]
    [Arguments("linux-musl-x64")]
    [Arguments("win-arm64")]
    public async Task ArchiveName_is_null_for_a_rid_with_no_release(string rid)
    {
        await Assert.That(ReleaseAssets.ArchiveName(rid, V152)).IsNull();
    }

    [Test]
    public async Task ChecksumName_appends_sha256()
    {
        await Assert.That(ReleaseAssets.ChecksumName("muster-1.5.2-win-x64.zip")).IsEqualTo("muster-1.5.2-win-x64.zip.sha256");
    }

    [Test]
    [Arguments("https://github.com/x/y/releases/download/v1/a.zip", false, true)]
    [Arguments("http://github.com/x/a.zip", false, false)]
    [Arguments("http://127.0.0.1:5000/a.zip", false, false)]
    [Arguments("http://127.0.0.1:5000/a.zip", true, true)]
    [Arguments("http://example.com/a.zip", true, false)]
    [Arguments("ftp://example.com/a.zip", true, false)]
    [Arguments("not a url", true, false)]
    public async Task IsAllowedUrl_is_https_only_with_a_loopback_http_seam_for_tests(string url, bool testSeam, bool expected)
    {
        await Assert.That(ReleaseAssets.IsAllowedUrl(url, testSeam)).IsEqualTo(expected);
    }
}
