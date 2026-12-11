using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Muster.E2E.Harness;

// a loopback stand-in for api.github.com: the latest-release json, the archive (behind a redirect, like github's cdn) and its .sha256
public sealed class FakeRelease : IDisposable
{
    public const string NEW_EXE = "the new exe bytes";
    public const string NEW_LIB = "the new native library";
    public const string LIB_NAME = "libnative.dat";

    readonly HttpListener _listener = new();
    readonly CancellationTokenSource _stop = new();
    readonly List<string> _requests = [];
    readonly string _archiveName;
    readonly byte[] _archive;
    readonly string _checksum;
    readonly string _tag;

    FakeRelease(string tag, string archiveName, byte[] archive, string checksum, int port)
    {
        _tag = tag;
        _archiveName = archiveName;
        _archive = archive;
        _checksum = checksum;
        Port = port;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(Serve);
    }

    public int Port { get; }

    // what MUSTER_RELEASES_URL points at
    public string LatestUrl => $"http://127.0.0.1:{Port}/repos/codywilliamson/muster/releases/latest";

    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    public static string ExeName => OperatingSystem.IsWindows() ? "muster.exe" : "muster";

    public static string Rid => RuntimeInformation.RuntimeIdentifier;

    // tag like v99.0.0. badChecksum serves a hash of other bytes
    public static FakeRelease Start(string tag, bool badChecksum = false)
    {
        var version = tag.TrimStart('v');
        var name = $"muster-{version}-{Rid}";
        var archiveName = OperatingSystem.IsWindows() ? name + ".zip" : name + ".tar.gz";
        var archive = BuildArchive(name);
        var hash = Convert.ToHexStringLower(SHA256.HashData(badChecksum ? "something else"u8.ToArray() : archive));
        return new FakeRelease(tag, archiveName, archive, $"{hash}  {archiveName}\n", RunningPort());
    }

    static int RunningPort() => RunningServer.FreePort();

    static byte[] BuildArchive(string folder)
    {
        using var stage = new TempFolder();
        var root = Path.Combine(stage.Path, folder);
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, ExeName), NEW_EXE);
        File.WriteAllText(Path.Combine(root, LIB_NAME), NEW_LIB);
        using var memory = new MemoryStream();
        if (OperatingSystem.IsWindows())
        {
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var file in Directory.GetFiles(root))
                {
                    zip.CreateEntryFromFile(file, $"{folder}/{System.IO.Path.GetFileName(file)}");
                }
            }
        }
        else
        {
            using var gzip = new GZipStream(memory, CompressionLevel.Fastest, leaveOpen: true);
            TarFile.CreateFromDirectory(stage.Path, gzip, includeBaseDirectory: false);
        }

        return memory.ToArray();
    }

    async Task Serve()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception) when (_stop.IsCancellationRequested || !_listener.IsListening)
            {
                return;
            }

            var path = context.Request.Url!.AbsolutePath;
            lock (_requests)
            {
                _requests.Add(path);
            }

            Respond(context, path);
        }
    }

    void Respond(HttpListenerContext context, string path)
    {
        var response = context.Response;
        var download = $"/download/{_archiveName}";
        var cdn = $"/cdn/{_archiveName}";
        if (path.EndsWith("/releases/latest", StringComparison.Ordinal))
        {
            Write(response, "application/json", Encoding.UTF8.GetBytes(LatestJson()));
        }
        else if (path == download)
        {
            response.StatusCode = (int)HttpStatusCode.Found;
            response.RedirectLocation = cdn;
        }
        else if (path == cdn)
        {
            Write(response, "application/octet-stream", _archive);
        }
        else if (path == download + ".sha256")
        {
            Write(response, "text/plain", Encoding.UTF8.GetBytes(_checksum));
        }
        else
        {
            response.StatusCode = (int)HttpStatusCode.NotFound;
        }

        response.Close();
    }

    string LatestJson()
    {
        var url = $"http://127.0.0.1:{Port}/download/{_archiveName}";
        return $$"""
            {"tag_name":"{{_tag}}","name":"{{_tag}}","assets":[
            {"name":"{{_archiveName}}","browser_download_url":"{{url}}","size":{{_archive.Length}}},
            {"name":"{{_archiveName}}.sha256","browser_download_url":"{{url}}.sha256","size":{{_checksum.Length}}}]}
            """;
    }

    static void Write(HttpListenerResponse response, string contentType, byte[] body)
    {
        response.ContentType = contentType;
        response.ContentLength64 = body.Length;
        response.OutputStream.Write(body);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
        _stop.Dispose();
    }

    sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "muster-e2e-archive-" + Guid.NewGuid().ToString("N"));

        public TempFolder() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
