using System.Net.Http.Headers;
using System.Text.Json;
using Muster.Shared;
using Muster.Shared.Json;

namespace Muster.Features.Update;

// muster's only network code. sends a User-Agent and nothing else: no auth, no ids, no paths
sealed class ReleaseClient(string latestUrl, bool testSeam, string version) : IDisposable
{
    public const string DEFAULT_LATEST_URL = "https://api.github.com/repos/codywilliamson/muster/releases/latest";
    static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    const string MANUAL = "try: download it by hand from https://github.com/codywilliamson/muster/releases/latest";

    // the default handler follows redirects and refuses an https to http downgrade
    readonly HttpClient _http = Create(version);

    static HttpClient Create(string version)
    {
        var http = new HttpClient { Timeout = Timeout };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("muster", version));
        return http;
    }

    public async Task<ReleaseInfo> LatestAsync(CancellationToken ct)
    {
        Require(latestUrl);
        try
        {
            await using var stream = await _http.GetStreamAsync(latestUrl, ct);
            var release = await JsonSerializer.DeserializeAsync(stream, MusterJson.Readable.ReleaseInfo, ct);
            return release is { TagName.Length: > 0 } ? release : throw new MusterException("the latest release has no tag", MANUAL);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new MusterException($"could not read the latest release ({e.Message})", MANUAL);
        }
    }

    public async Task DownloadAsync(string url, string path, CancellationToken ct)
    {
        Require(url);
        try
        {
            await using var source = await _http.GetStreamAsync(url, ct);
            await using var target = File.Create(path);
            await source.CopyToAsync(target, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new MusterException($"download failed ({e.Message})", MANUAL);
        }
    }

    void Require(string url)
    {
        if (!ReleaseAssets.IsAllowedUrl(url, testSeam))
        {
            throw new MusterException($"refusing to fetch '{url}', only https is allowed", MANUAL);
        }
    }

    public void Dispose() => _http.Dispose();
}
