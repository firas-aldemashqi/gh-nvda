# Builds the one release file: GhNvda-Setup-<version>-win-x64.exe
#
# What it does, in order:
#   1. reads the version from Directory.Build.props (the one place it is written);
#   2. publishes the framework-dependent app into payload/app;
#   3. copies the .NET 10 desktop runtime it carries into payload/runtime, from the SDK's packs or from a
#      folder you pass in, so the installer can fall back to it on a machine that has none;
#   4. zips both into payload.zip and builds the installer, which embeds that zip as a resource;
#   5. copies the single executable to dist\GhNvda-Setup-<version>-win-x64.exe.
#
# Nothing here downloads anything: the runtime has to be on the machine that builds the release, and the
# installer never fetches it at install time either.
param(
    [string]$RuntimeDirectory = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
$version = ([regex]::Match($props, '<Version>([^<]+)</Version>')).Groups[1].Value
if ([string]::IsNullOrWhiteSpace($version)) { throw 'Directory.Build.props has no <Version>' }

$payload = Join-Path $root 'payload'
$appPayload = Join-Path $payload 'app'
$runtimePayload = Join-Path $payload 'runtime'
$zip = Join-Path $root 'payload.zip'
$dist = Join-Path $root 'dist'

if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force -Path $appPayload, $runtimePayload, $dist | Out-Null

Write-Host "publishing the framework-dependent app $version"
dotnet publish 'src/GhNvda.App/GhNvda.App.csproj' -c $Configuration -p:EnableWindowsTargeting=true -o $appPayload
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

if ([string]::IsNullOrWhiteSpace($RuntimeDirectory)) {
    # The desktop runtime that matches the SDK building this release. A machine with the SDK has the packs.
    $packs = Join-Path (Split-Path -Parent (Get-Command dotnet).Source) 'packs'
    $candidates = @()

    if (Test-Path $packs) {
        $candidates = Get-ChildItem $packs -Directory |
            Where-Object { $_.Name -like 'Microsoft.WindowsDesktop.App.Runtime.win-x64*' -and $_.Name -match '\.10\.' } |
            ForEach-Object { Join-Path $_.FullName '10.0.0' } |
            Where-Object { Test-Path $_ }
    }

    $RuntimeDirectory = $candidates | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($RuntimeDirectory) -or -not (Test-Path $RuntimeDirectory)) {
    throw 'No .NET 10 desktop runtime found to carry. Pass -RuntimeDirectory with a win-x64 Microsoft.WindowsDesktop.App runtime folder.'
}

Write-Host "carrying the runtime from $RuntimeDirectory"
Copy-Item (Join-Path $RuntimeDirectory '*') $runtimePayload -Recurse -Force

Write-Host 'packing the payload'
Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $zip -CompressionLevel Optimal
if (-not (Test-Path $zip)) { throw 'the payload archive was not written' }

Write-Host 'building the installer with the payload inside it'
# One file that runs on a machine with no .NET at all: a plain build leaves the payload in
# GhNvda.Installer.dll and the .exe as a 160 KB apphost, and a framework-dependent exe cannot start on
# the very machine the carried runtime exists for.
$publishDir = Join-Path $root 'out/installer'
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
dotnet publish 'src/GhNvda.Installer/GhNvda.Installer.csproj' -c $Configuration -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw 'installer publish failed' }

$built = Join-Path $publishDir 'GhNvda.Installer.exe'
if (-not (Test-Path $built)) { throw "the installer was not built at $built" }

$asset = Join-Path $dist "GhNvda-Setup-$version-win-x64.exe"
Copy-Item $built $asset -Force
Remove-Item $publishDir -Recurse -Force

# The payload is a build input, not something to commit or ship beside the release.
Remove-Item $zip -Force
Remove-Item $payload -Recurse -Force

$size = [math]::Round((Get-Item $asset).Length / 1MB, 1)
Write-Host "release asset: $asset ($size MB)"
