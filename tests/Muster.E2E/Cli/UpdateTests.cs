using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Muster.E2E.Harness;

namespace Muster.E2E.Cli;

// `muster update` on a copy of the published exe, against a loopback server that plays github
public class UpdateTests
{
    const string RELEASES_URL = "MUSTER_RELEASES_URL";

    sealed class Install : IDisposable
    {
        Install(string dir) => Dir = dir;

        public string Dir { get; }

        public string Exe => Path.Combine(Dir, FakeRelease.ExeName);

        public static Install Create()
        {
            var dir = Path.Combine(Path.GetTempPath(), "muster-e2e-install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.Copy(NativeExe.Path, Path.Combine(dir, FakeRelease.ExeName));
            return new Install(dir);
        }

        public string[] Files() => Directory.GetFiles(Dir).Select(Path.GetFileName).Order().ToArray()!;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Dir, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // windows can keep the renamed exe mapped briefly after the server exits
            }
        }
    }

    static async Task<CliRun> RunInstalled(Install install, FakeRelease release, FakeHome home, bool agent, params string[] args)
    {
        var environment = new Dictionary<string, string>(home.Environment) { [RELEASES_URL] = release.LatestUrl };
        var psi = MusterProcess.StartInfo(args, agent, environment);
        psi.FileName = install.Exe;
        using var process = System.Diagnostics.Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(MusterProcess.Timeout);
        await process.WaitForExitAsync(cts.Token);
        var text = await stdout;
        return new CliRun(process.ExitCode, text, System.Text.Encoding.UTF8.GetBytes(text), await stderr);
    }

    static async Task<string> CurrentVersion(Install install)
    {
        var psi = MusterProcess.StartInfo(["--version"]);
        psi.FileName = install.Exe;
        using var process = System.Diagnostics.Process.Start(psi)!;
        var text = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return text.Trim().Split(' ')[0];
    }

    [Test]
    public async Task Update_yes_swaps_in_the_archive_files_and_keeps_old_copies()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        using var release = FakeRelease.Start("v99.0.0");
        var oldSize = new FileInfo(install.Exe).Length;
        var current = await CurrentVersion(install);

        var run = await RunInstalled(install, release, home, agent: false, "update", "--yes", "--plain");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Lines).IsEquivalentTo(new[] { $"update updated {current} 99.0.0" });
        await Assert.That(File.ReadAllText(install.Exe)).IsEqualTo(FakeRelease.NEW_EXE);
        await Assert.That(File.ReadAllText(Path.Combine(install.Dir, FakeRelease.LIB_NAME))).IsEqualTo(FakeRelease.NEW_LIB);
        await Assert.That(new FileInfo(install.Exe + ".old").Length).IsEqualTo(oldSize);
        await Assert.That(install.Files()).IsEquivalentTo(new[] { FakeRelease.ExeName, FakeRelease.ExeName + ".old", FakeRelease.LIB_NAME }.Order());
        await Assert.That(run.Stderr).Contains("muster serve");
        await Assert.That(release.Requests.Any(r => r.StartsWith("/cdn/", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Update_check_reports_current_and_latest_without_downloading()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        using var release = FakeRelease.Start("v99.0.0");
        var current = await CurrentVersion(install);

        var run = await RunInstalled(install, release, home, agent: false, "update", "--check", "--plain");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Lines).IsEquivalentTo(new[] { $"update available {current} 99.0.0" });
        await Assert.That(release.Requests.Any(r => r.Contains("/download/", StringComparison.Ordinal) || r.Contains("/cdn/", StringComparison.Ordinal))).IsFalse();
        await Assert.That(install.Files()).IsEquivalentTo(new[] { FakeRelease.ExeName });
    }

    [Test]
    public async Task Update_says_up_to_date_when_latest_is_not_newer_and_exits_zero()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        var current = await CurrentVersion(install);
        using var release = FakeRelease.Start("v" + current);

        var run = await RunInstalled(install, release, home, agent: false, "update", "--yes", "--plain");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Lines).IsEquivalentTo(new[] { $"update up_to_date {current} {current}" });
        await Assert.That(install.Files()).IsEquivalentTo(new[] { FakeRelease.ExeName });
    }

    [Test]
    public async Task Update_in_agent_mode_without_yes_exits_two_and_names_the_flag()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        using var release = FakeRelease.Start("v99.0.0");

        var run = await RunInstalled(install, release, home, agent: true, "update");

        await Assert.That(run.ExitCode).IsEqualTo(2);
        await Assert.That(run.Stderr).Contains("try: muster update --yes");
        await Assert.That(install.Files()).IsEquivalentTo(new[] { FakeRelease.ExeName });
    }

    [Test]
    public async Task Update_fails_closed_on_a_checksum_mismatch_and_touches_nothing()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        using var release = FakeRelease.Start("v99.0.0", badChecksum: true);

        var run = await RunInstalled(install, release, home, agent: false, "update", "--yes", "--plain");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Stderr).Contains("checksum");
        await Assert.That(install.Files()).IsEquivalentTo(new[] { FakeRelease.ExeName });
    }

    [Test]
    public async Task Update_json_prints_one_snake_case_object()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        using var release = FakeRelease.Start("v99.0.0");
        var current = await CurrentVersion(install);

        var run = await RunInstalled(install, release, home, agent: false, "update", "--yes", "--json");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Lines.Length).IsEqualTo(1);
        var json = JsonDocument.Parse(run.Lines[0]).RootElement;
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("updated");
        await Assert.That(json.GetProperty("current").GetString()).IsEqualTo(current);
        await Assert.That(json.GetProperty("latest").GetString()).IsEqualTo("99.0.0");
        await Assert.That(json.GetProperty("files").GetInt32()).IsEqualTo(2);
        await Assert.That(json.GetProperty("asset").GetString()).StartsWith("muster-99.0.0-");
    }

    [Test]
    public async Task Serve_update_requires_local_request_and_confirmed_version_then_keeps_health()
    {
        using var install = Install.Create();
        using var home = FakeHome.Create();
        using var release = FakeRelease.Start("v99.0.0");
        var port = RunningServer.FreePort();
        var environment = new Dictionary<string, string>(home.Environment) { [RELEASES_URL] = release.LatestUrl };
        var psi = MusterProcess.StartInfo(["serve", "--port", port.ToString(), "--plain"], environment: environment);
        psi.FileName = install.Exe;
        using var process = Process.Start(psi)!;
        using var cts = new CancellationTokenSource(MusterProcess.Timeout);
        try
        {
            var listening = await process.StandardOutput.ReadLineAsync(cts.Token);
            await Assert.That(listening).IsEqualTo($"listening http://127.0.0.1:{port}/");
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = MusterProcess.Timeout };

            using var check = await http.GetAsync("/api/update", cts.Token);
            await Assert.That(check.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var available = JsonDocument.Parse(await check.Content.ReadAsStringAsync(cts.Token)).RootElement;
            await Assert.That(available.GetProperty("status").GetString()).IsEqualTo("available");
            await Assert.That(available.GetProperty("latest").GetString()).IsEqualTo("99.0.0");
            var current = available.GetProperty("current").GetString();
            await Assert.That(current).IsNotNull();

            using var missing = new HttpRequestMessage(HttpMethod.Post, "/api/update");
            missing.Headers.TryAddWithoutValidation("Origin", $"http://127.0.0.1:{port}");
            using var missingResponse = await http.SendAsync(missing, cts.Token);
            await Assert.That(missingResponse.IsSuccessStatusCode).IsFalse();

            using var foreign = new HttpRequestMessage(HttpMethod.Post, "/api/update");
            foreign.Headers.TryAddWithoutValidation("Origin", "http://example.com");
            foreign.Headers.TryAddWithoutValidation("X-Muster-Update", "99.0.0");
            using var foreignResponse = await http.SendAsync(foreign, cts.Token);
            await Assert.That(foreignResponse.IsSuccessStatusCode).IsFalse();
            using var stale = new HttpRequestMessage(HttpMethod.Post, "/api/update");
            stale.Headers.TryAddWithoutValidation("Origin", $"http://127.0.0.1:{port}");
            stale.Headers.TryAddWithoutValidation("X-Muster-Update", "98.0.0");
            using var conflict = await http.SendAsync(stale, cts.Token);
            await Assert.That(conflict.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
            await Assert.That(install.Files()).IsEquivalentTo(new[] { FakeRelease.ExeName });

            using var update = new HttpRequestMessage(HttpMethod.Post, "/api/update");
            update.Headers.TryAddWithoutValidation("Origin", $"http://127.0.0.1:{port}");
            update.Headers.TryAddWithoutValidation("X-Muster-Update", "99.0.0");
            using var response = await http.SendAsync(update, cts.Token);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cts.Token)).RootElement;
            await Assert.That(result.GetProperty("status").GetString()).IsEqualTo("updated");
            await Assert.That(result.GetProperty("current").GetString()).IsEqualTo(current);
            await Assert.That(result.GetProperty("latest").GetString()).IsEqualTo("99.0.0");
            using var after = JsonDocument.Parse(await http.GetStringAsync("/api/update", cts.Token));
            await Assert.That(after.RootElement.GetProperty("status").GetString()).IsEqualTo("updated");
            await Assert.That((await http.GetStringAsync("/healthz", cts.Token)).Trim()).IsEqualTo("ok");
            await Assert.That(File.ReadAllText(install.Exe)).IsEqualTo(FakeRelease.NEW_EXE);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            await process.WaitForExitAsync();
        }
    }

}
