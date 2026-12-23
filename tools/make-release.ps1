# Builds the one release file: dist\GhNvda-Setup-<version>-win-x64.exe
#
# What it does, in order:
#   1. reads the version from Directory.Build.props (the one place it is written);
#   2. publishes the framework-dependent app into payload/app;
#   3. publishes the same app self-contained into payload/runtime, so the installer can lay down an app that
#      carries its own .NET 10 desktop runtime on a machine that has none;
#   4. zips both into payload.zip at the repository root;
#   5. publishes the installer as a SELF-CONTAINED SINGLE FILE with compression, so the payload really is
#      inside the executable and the executable really starts on a machine with no .NET;
#   6. copies it to dist\GhNvda-Setup-<version>-win-x64.exe and fails if the file is under 40 MB, which is
#      how a payload that was never embedded, or a build that only shipped the apphost, gets caught.
#
# Nothing here downloads anything at install time, and the installer never fetches the runtime either.
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# The release file carries the app plus the desktop runtime. Under this size the payload is missing.
$minimumReleaseBytes = 40MB

$props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
$version = ([regex]::Match($props, '<Version>([^<]+)</Version>')).Groups[1].Value
if ([string]::IsNullOrWhiteSpace($version)) { throw 'Directory.Build.props has no <Version>' }

$payload = Join-Path $root 'payload'
$appPayload = Join-Path $payload 'app'
$runtimePayload = Join-Path $payload 'runtime'
$zip = Join-Path $root 'payload.zip'
$dist = Join-Path $root 'dist'
$publishDirectory = Join-Path $root 'artifacts/installer'

if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
if (Test-Path $publishDirectory) { Remove-Item $publishDirectory -Recurse -Force }
New-Item -ItemType Directory -Force -Path $appPayload, $runtimePayload, $dist | Out-Null

Write-Host "publishing the framework-dependent app $version"
dotnet publish 'src/GhNvda.App/GhNvda.App.csproj' -c $Configuration -p:EnableWindowsTargeting=true -o $appPayload
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

# The runtime the installer carries is a self-contained publish of the app itself: both shared frameworks
# and the host, written by the SDK with a runtimeconfig that matches those exact files. Copying a shared
# framework folder instead gives an app that installs and then cannot start, because it is missing the base
# runtime and the host, and its runtimeconfig names a version nobody checked.
Write-Host 'publishing the self-contained app the installer carries as its runtime'
dotnet publish 'src/GhNvda.App/GhNvda.App.csproj' `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:EnableWindowsTargeting=true `
    -o $runtimePayload
if ($LASTEXITCODE -ne 0) { throw 'the self-contained publish failed' }

if (-not (Test-Path (Join-Path $runtimePayload 'GhNvda.App.runtimeconfig.json'))) {
    throw 'the self-contained publish has no runtimeconfig: the carried runtime cannot be installed as-is'
}

Write-Host 'packing the payload at the repository root'
Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $zip -CompressionLevel Optimal
if (-not (Test-Path $zip)) { throw 'the payload archive was not written' }

# The installer is published, not merely built: a plain build ships the apphost and leaves everything else
# in a dll beside it, which is not a file that starts on the machine this exists for.
Write-Host 'publishing the installer as a self-contained single file'
dotnet publish 'src/GhNvda.Installer/GhNvda.Installer.csproj' `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:RequirePayload=true `
    -p:EnableWindowsTargeting=true `
    -o $publishDirectory
if ($LASTEXITCODE -ne 0) { throw 'installer publish failed' }

$published = Join-Path $publishDirectory 'GhNvda.Installer.exe'
if (-not (Test-Path $published)) { throw "the installer was not published at $published" }

$asset = Join-Path $dist "GhNvda-Setup-$version-win-x64.exe"
Copy-Item $published $asset -Force

# The guard: the release carries the app and the runtime, so a small file means the payload is not in it.
$size = (Get-Item $asset).Length
if ($size -lt $minimumReleaseBytes) {
    throw ("the release file is {0:N1} MB, under the {1:N0} MB floor: the payload is not embedded or the " -f ($size / 1MB), ($minimumReleaseBytes / 1MB)) +
          'installer was not published as a self-contained single file.'
}

# The payload is a build input, not something to commit or ship beside the release.
Remove-Item $zip -Force
Remove-Item $payload -Recurse -Force

Write-Host ("release asset: {0} ({1:N1} MB)" -f $asset, ($size / 1MB))
