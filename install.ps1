# installs muster for the current user, no admin needed:
#   irm https://raw.githubusercontent.com/codywilliamson/muster/main/install.ps1 | iex
# env: MUSTER_INSTALL_DIR, MUSTER_VERSION (e.g. 1.6.1), MUSTER_FORCE=1 (reinstall), MUSTER_NO_PATH=1 (skip PATH edit)
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $repo = 'codywilliamson/muster'
    $releasesPage = "https://github.com/$repo/releases"
    $rateLimitNote = 'GitHub allows 60 unauthenticated API requests per hour per IP, so this may be a rate limit.'

    # appends $dir to the Path value of $key without expanding it: keeps %VARS% and the value kind
    function Add-ToPathValue($key, [string]$dir) {
        $raw = [string]$key.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        $kind = [Microsoft.Win32.RegistryValueKind]::ExpandString
        try { if ($key.GetValueKind('Path') -eq [Microsoft.Win32.RegistryValueKind]::String) { $kind = [Microsoft.Win32.RegistryValueKind]::String } } catch { $kind = [Microsoft.Win32.RegistryValueKind]::ExpandString }
        $want = $dir.TrimEnd('\').ToLowerInvariant()
        foreach ($entry in ($raw -split ';')) {
            $e = $entry.Trim()
            if (-not $e) { continue }
            foreach ($form in @($e, [Environment]::ExpandEnvironmentVariables($e))) {
                if ($form.TrimEnd('\').ToLowerInvariant() -eq $want) { return 'present' }
            }
        }
        $new = if ($raw.Trim()) { $raw.TrimEnd(';', ' ') + ';' + $dir } else { $dir }
        $key.SetValue('Path', $new, $kind)
        return 'added'
    }

    $arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    if ($arch -eq 'ARM64') {
        Write-Host 'this is Windows on ARM: installing the x64 build, which runs under emulation'
    }
    elseif ($arch -ne 'AMD64') {
        throw "muster only ships a win-x64 build and this machine is $arch. Releases: $releasesPage"
    }

    $installDir = if ($env:MUSTER_INSTALL_DIR) { $env:MUSTER_INSTALL_DIR } else { Join-Path $env:LOCALAPPDATA 'Programs\muster' }
    $installDir = [IO.Path]::GetFullPath($installDir)
    $exe = Join-Path $installDir 'muster.exe'
    if (Test-Path -LiteralPath $exe) {
        if (-not $env:MUSTER_FORCE) {
            throw "muster is already installed at $installDir. Run 'muster update' to upgrade, or set `$env:MUSTER_FORCE=1 to reinstall."
        }
        try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close() }
        catch { throw "$exe is in use. Close muster (and any 'muster serve') first, then run this again." }
    }

    $headers = @{ 'User-Agent' = 'muster-install'; 'Accept' = 'application/vnd.github+json' }
    $api = "https://api.github.com/repos/$repo/releases"
    $releaseUrl = if ($env:MUSTER_VERSION) { "$api/tags/v$($env:MUSTER_VERSION.TrimStart('v'))" } else { "$api/latest" }
    Write-Host "looking up the release ($releaseUrl)"
    try { $release = Invoke-RestMethod -Uri $releaseUrl -Headers $headers -UseBasicParsing }
    catch { throw "could not read the release: $($_.Exception.Message). $rateLimitNote Releases: $releasesPage" }
    $version = $release.tag_name.TrimStart('v')
    $archiveName = "muster-$version-win-x64.zip"
    $archiveAsset = $release.assets | Where-Object { $_.name -eq $archiveName } | Select-Object -First 1
    $sumAsset = $release.assets | Where-Object { $_.name -eq "$archiveName.sha256" } | Select-Object -First 1
    if (-not $archiveAsset -or -not $sumAsset) {
        throw "release $($release.tag_name) has no $archiveName and $archiveName.sha256. Releases: $releasesPage"
    }
    foreach ($asset in @($archiveAsset, $sumAsset)) {
        if (-not $asset.browser_download_url.StartsWith("https://github.com/$repo/releases/download/")) {
            throw "unexpected download url $($asset.browser_download_url)"
        }
    }

    $work = Join-Path ([IO.Path]::GetTempPath()) ("muster-install-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null
    $swapped = New-Object System.Collections.ArrayList
    try {
        $zip = Join-Path $work $archiveName
        Write-Host "downloading $archiveName"
        try {
            Invoke-WebRequest -Uri $archiveAsset.browser_download_url -OutFile $zip -Headers @{ 'User-Agent' = 'muster-install' } -UseBasicParsing
            $sumText = (Invoke-WebRequest -Uri $sumAsset.browser_download_url -Headers @{ 'User-Agent' = 'muster-install' } -UseBasicParsing).Content
        }
        catch { throw "download failed: $($_.Exception.Message). Releases: $releasesPage" }
        if ($sumText -is [byte[]]) { $sumText = [Text.Encoding]::ASCII.GetString($sumText) }
        $expected = ($sumText.Trim() -split '\s+')[0].ToLowerInvariant()
        if ($expected -notmatch '^[0-9a-f]{64}$') { throw "the .sha256 file is malformed, nothing was installed" }
        $actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $expected) { throw "sha256 mismatch (expected $expected, got $actual), nothing was installed" }
        Write-Host "sha256 ok"

        $stage = Join-Path $work 'x'
        # not Expand-Archive: modules like Pscx shadow it with a different signature
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $stage)
        $payload = Get-ChildItem -LiteralPath $stage -Directory | Select-Object -First 1
        if (-not $payload -or -not (Test-Path -LiteralPath (Join-Path $payload.FullName 'muster.exe'))) {
            throw "the archive has no muster.exe, nothing was installed"
        }

        New-Item -ItemType Directory -Path $installDir -Force | Out-Null
        try {
            foreach ($file in Get-ChildItem -LiteralPath $payload.FullName -File) {
                $target = Join-Path $installDir $file.Name
                $old = "$target.old"
                if (Test-Path -LiteralPath $target) {
                    Remove-Item -LiteralPath $old -Force -ErrorAction SilentlyContinue
                    Move-Item -LiteralPath $target -Destination $old
                }
                [void]$swapped.Add($target)
                Move-Item -LiteralPath $file.FullName -Destination $target
            }
        }
        catch {
            $failure = $_.Exception.Message
            foreach ($target in $swapped) {
                Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue
                if (Test-Path -LiteralPath "$target.old") { Move-Item -LiteralPath "$target.old" -Destination $target -Force }
            }
            throw "install failed and the old files were restored: $failure"
        }
        foreach ($target in $swapped) { Remove-Item -LiteralPath "$target.old" -Force -ErrorAction SilentlyContinue }
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host "installed muster $version to $installDir"

    $normalized = $installDir.TrimEnd('\').ToLowerInvariant()
    $inSession = @($env:Path -split ';' | Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\').ToLowerInvariant() }) -contains $normalized
    if (-not $inSession) { $env:Path = "$installDir;$env:Path" }
    if ($env:MUSTER_NO_PATH) {
        Write-Host "MUSTER_NO_PATH is set, your user PATH was not changed"
    }
    else {
        $envKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
        try { $pathResult = Add-ToPathValue $envKey $installDir } finally { $envKey.Close() }
        if ($pathResult -eq 'added') { Write-Host "added $installDir to your user PATH, open a new terminal to pick it up" }
        else { Write-Host "$installDir is already on your user PATH" }
    }

    & $exe --version
    Write-Host "next: muster, or muster update later to upgrade"
}
