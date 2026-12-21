using Muster.Shared;
using Muster.Shared.Json;

namespace Muster.Features.Update;

public sealed record UpdateOptions(bool Check, bool Yes, bool Force);

// the cli and local dashboard share release selection and checksum-verified installation
public sealed class UpdateCommand(RunContext run)
{
    public const string RELEASES_URL_VARIABLE = "MUSTER_RELEASES_URL";
    const string MANUAL = "try: download it by hand from https://github.com/codywilliamson/muster/releases/latest";
    const string STAGE_PREFIX = ".muster-update-";
    const string EXE_STEM = "muster";

    public async Task<(ReleaseInfo Release, ReleaseVersion Current, ReleaseVersion Latest)> CheckLatestAsync(CancellationToken ct)
    {
        using var client = Client();
        var release = await client.LatestAsync(ct);
        var current = ReleaseVersion.Parse(run.Env.Version) ?? new ReleaseVersion(0, 0, 0);
        var latest = ReleaseVersion.Parse(release.TagName)
            ?? throw new MusterException($"the latest release tag '{release.TagName}' is not a version", MANUAL);
        return (release, current, latest);
    }

    public async Task<int> InstallPinnedAsync(ReleaseInfo release, ReleaseVersion latest, CancellationToken ct, Action<string>? confirm = null)
    {
        if (ReleaseVersion.Parse(release.TagName) != latest)
        {
            throw new MusterException("the selected release version changed", MANUAL);
        }
        var env = run.Env;
        using var client = Client();
        var installDirectory = InstallDirectory(env.ProcessPath);
        var archiveName = ReleaseAssets.ArchiveName(env.RuntimeId, latest)
            ?? throw new MusterException($"no release build for {env.RuntimeId}", MANUAL);
        var archive = Asset(release, archiveName);
        var checksum = Asset(release, ReleaseAssets.ChecksumName(archiveName));
        confirm?.Invoke(installDirectory);
        return await InstallAsync(client, archive, checksum, archiveName, installDirectory, ct);
    }

    ReleaseClient Client()
    {
        var overrideUrl = run.Env.GetVariable(RELEASES_URL_VARIABLE);
        var testSeam = !string.IsNullOrEmpty(overrideUrl);
        return new ReleaseClient(testSeam ? overrideUrl! : ReleaseClient.DEFAULT_LATEST_URL, testSeam, run.Env.Version);
    }

    public async Task<ExitCode> RunAsync(UpdateOptions options, CancellationToken ct)
    {
        var env = run.Env;
        SweepLeftovers(env.ProcessPath);
        var (release, current, latest) = await CheckLatestAsync(ct);
        if (!latest.IsNewerThan(current))
        {
            return Report(UpdateStatus.UP_TO_DATE, current, latest, "up to date");
        }

        if (options.Check)
        {
            return Report(UpdateStatus.AVAILABLE, current, latest, $"{latest} available");
        }

        if (current.IsDevBuild && !options.Force)
        {
            throw MusterException.Usage("this is a dev build (0.0.0), updating would replace it", $"try: {AppInfo.NAME} update --force");
        }

        var archiveName = ReleaseAssets.ArchiveName(env.RuntimeId, latest)
            ?? throw new MusterException($"no release build for {env.RuntimeId}", MANUAL);
        var files = await InstallPinnedAsync(release, latest, ct,
            directory => run.Confirm($"replace muster {current} with {latest} in {directory}", options.Yes));

        run.Reporter.Info($"muster {latest} is installed. a running {AppInfo.NAME} serve keeps the old version until you restart it");
        return Report(UpdateStatus.UPDATED, current, latest, $"{current} -> {latest}", archiveName, files);
    }

    async Task<int> InstallAsync(ReleaseClient client, ReleaseAsset archive, ReleaseAsset checksum, string archiveName, string installDirectory, CancellationToken ct)
    {
        // same volume as the install, so the final moves are renames
        var stage = Path.Combine(installDirectory, STAGE_PREFIX + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(stage);
            var archivePath = Path.Combine(stage, archiveName);
            var checksumPath = archivePath + ".sha256";
            run.Reporter.Info($"downloading {archiveName}");
            await client.DownloadAsync(archive.BrowserDownloadUrl, archivePath, ReleaseClient.MAX_ARCHIVE_BYTES, ct);
            await client.DownloadAsync(checksum.BrowserDownloadUrl, checksumPath, ReleaseClient.MAX_CHECKSUM_BYTES, ct);
            ChecksumFile.Verify(archivePath, await File.ReadAllTextAsync(checksumPath, ct));

            var root = ArchiveExtractor.Extract(archivePath, Path.Combine(stage, "files"));
            var plan = ArchiveExtractor.Plan(root, installDirectory);
            if (plan.Count == 0)
            {
                throw new MusterException("the release archive is empty", MANUAL);
            }

            FileSwap.Apply(plan);
            return plan.Count;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new MusterException($"could not install the update ({e.Message})", MANUAL);
        }
        finally
        {
            try
            {
                Directory.Delete(stage, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // best effort, it is a dot folder next to the exe
            }
        }
    }

    // runs on every update outcome (up to date, --check, updating), so .old copies from the last update go as soon as nothing holds them
    static void SweepLeftovers(string? processPath)
    {
        if (processPath is null || !Path.GetFileNameWithoutExtension(processPath).Equals(EXE_STEM, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var directory = Path.GetDirectoryName(processPath)!;
        if (!Directory.Exists(directory))
        {
            return;
        }

        try
        {
            FileSwap.DeleteLeftovers(directory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // cleanup is best effort and must not fail an update or a check
        }
    }

    // a `dotnet muster.dll` run has the dotnet host as its process path, and replacing that would be wrong
    static string InstallDirectory(string? processPath)
    {
        if (processPath is null || !Path.GetFileNameWithoutExtension(processPath).Equals(EXE_STEM, StringComparison.OrdinalIgnoreCase))
        {
            throw new MusterException("update only works on the muster executable", MANUAL);
        }

        return Path.GetDirectoryName(processPath)!;
    }

    static ReleaseAsset Asset(ReleaseInfo release, string name) =>
        release.Assets?.FirstOrDefault(a => a.Name == name)
        ?? throw new MusterException($"the latest release has no {name}", MANUAL);

    ExitCode Report(string status, ReleaseVersion current, ReleaseVersion latest, string summary, string? asset = null, int? files = null)
    {
        UpdateWriters.For(run.Mode).Write(new UpdateLine(asset, current.ToString(), files, latest.ToString(), status), run.Elapsed);
        run.Summary = summary;
        return ExitCode.Success;
    }
}
