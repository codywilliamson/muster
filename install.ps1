# installs muster for the current user, no admin needed:
#   irm https://raw.githubusercontent.com/codywilliamson/muster/main/install.ps1 | iex
# env: MUSTER_INSTALL_DIR, MUSTER_VERSION (e.g. 1.6.1), MUSTER_FORCE=1 (reinstall), MUSTER_NO_PATH=1 (skip PATH edit)
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $repo = 'codywilliamson/muster'
    $releasesPage = "https://github.com/$repo/releases"
    $arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    if ($arch -ne 'AMD64') {
        throw "muster only ships a win-x64 build and this machine is $arch. Releases: $releasesPage"
    }

    $installDir = if ($env:MUSTER_INSTALL_DIR) { $env:MUSTER_INSTALL_DIR } else { Join-Path $env:LOCALAPPDATA 'Programs\muster' }
    $exe = Join-Path $installDir 'muster.exe'
    if ((Test-Path -LiteralPath $exe) -and -not $env:MUSTER_FORCE) {
        throw "muster is already installed at $installDir. Run 'muster update' to upgrade, or set `$env:MUSTER_FORCE=1 to reinstall."
    }

    $headers = @{ 'User-Agent' = 'muster-install'; 'Accept' = 'application/vnd.github+json' }
    $api = "https://api.github.com/repos/$repo/releases"
    $releaseUrl = if ($env:MUSTER_VERSION) { "$api/tags/v$($env:MUSTER_VERSION.TrimStart('v'))" } else { "$api/latest" }
    Write-Host "looking up the release ($releaseUrl)"
    $release = Invoke-RestMethod -Uri $releaseUrl -Headers $headers -UseBasicParsing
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
    try {
        $zip = Join-Path $work $archiveName
        Write-Host "downloading $archiveName"
        Invoke-WebRequest -Uri $archiveAsset.browser_download_url -OutFile $zip -Headers @{ 'User-Agent' = 'muster-install' } -UseBasicParsing
        $sumText = (Invoke-WebRequest -Uri $sumAsset.browser_download_url -Headers @{ 'User-Agent' = 'muster-install' } -UseBasicParsing).Content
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
        foreach ($file in Get-ChildItem -LiteralPath $payload.FullName -File) {
            Move-Item -LiteralPath $file.FullName -Destination (Join-Path $installDir $file.Name) -Force
        }
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host "installed muster $version to $installDir"

    $normalized = $installDir.TrimEnd('\')
    $onPath = { param($list) @($list -split ';' | Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\') }) -contains $normalized }
    if (-not (& $onPath $env:Path)) { $env:Path = "$installDir;$env:Path" }
    if ($env:MUSTER_NO_PATH) {
        Write-Host "MUSTER_NO_PATH is set, your user PATH was not changed"
    }
    else {
        $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
        if (& $onPath $userPath) {
            Write-Host "$installDir is already on your user PATH"
        }
        else {
            $newPath = if ($userPath) { $userPath.TrimEnd(';') + ";$installDir" } else { $installDir }
            [Environment]::SetEnvironmentVariable('Path', $newPath, 'User')
            Write-Host "added $installDir to your user PATH (new terminals pick it up)"
        }
    }

    & $exe --version
    Write-Host "next: muster, or muster update later to upgrade"
}
