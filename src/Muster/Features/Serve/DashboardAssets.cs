using System.Text;

namespace Muster.Features.Serve;

public sealed record Asset(byte[] Bytes, string ContentType);

// the built dashboard (web/dist) embedded in the exe as web/<path> resources.
// a build without web/dist still serves a one-page note instead of failing
public sealed class DashboardAssets
{
    const string PREFIX = "web/";
    const string INDEX = "index.html";
    const string HTML = "text/html; charset=utf-8";

    const string NOT_BUILT_PAGE = """
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8"><title>muster</title>
        <style>body{font:16px/1.5 system-ui,sans-serif;margin:4rem auto;max-width:36rem;padding:0 1rem;color:#222}code{background:#eee;padding:.1rem .3rem;border-radius:3px}</style>
        </head><body>
        <h1>muster is running</h1>
        <p>This build has no dashboard. Build it with <code>dotnet build.cs publish</code>, or read the data directly at <a href="/api/roster">/api/roster</a>.</p>
        </body></html>
        """;

    static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = HTML,
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".json"] = "application/json; charset=utf-8",
        [".map"] = "application/json; charset=utf-8",
        [".png"] = "image/png",
        [".ico"] = "image/x-icon",
        [".webp"] = "image/webp",
        [".woff2"] = "font/woff2",
        [".txt"] = "text/plain; charset=utf-8",
    };

    readonly Dictionary<string, Asset> _assets;

    DashboardAssets(Dictionary<string, Asset> assets) => _assets = assets;

    public bool Built { get; private init; }

    public static DashboardAssets FromExe()
    {
        var assembly = typeof(DashboardAssets).Assembly;
        var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames())
        {
            // msbuild's RecursiveDir uses \ on windows
            var path = name.Replace('\\', '/');
            if (!path.StartsWith(PREFIX, StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            assets[path[PREFIX.Length..]] = new Asset(buffer.ToArray(), ContentTypeOf(path));
        }

        var built = assets.ContainsKey(INDEX);
        if (!built)
        {
            assets[INDEX] = new Asset(Encoding.UTF8.GetBytes(NOT_BUILT_PAGE), HTML);
        }
        return new DashboardAssets(assets) { Built = built };
    }

    // "/" is the index, everything else is looked up as given. no directory walking, so .. can't escape
    public Asset? Find(string requestPath)
    {
        var path = requestPath.TrimStart('/');
        return _assets.GetValueOrDefault(path.Length == 0 ? INDEX : path);
    }

    static string ContentTypeOf(string path) =>
        ContentTypes.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");
}
