using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Api;
using GhNvda.Services.Installation;

namespace GhNvda.Services.Updates;

/// <summary>
/// Checks public GitHub Releases of <c>firas-aldemashqi/gh-nvda</c>, matches the installed edition
/// (Light or Full), verifies the SHA-256 checksum from <c>SHA256SUMS.txt</c>, and launches the
/// Inno Setup installer silently to upgrade and relaunch the app.
/// </summary>
public sealed class GitHubUpdateService : IDisposable
{
    /// <summary>Public releases endpoint for this open-source repository.</summary>
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/firas-aldemashqi/gh-nvda/releases/latest";

    /// <summary>Release asset name for the Full (self-contained) Inno Setup installer.</summary>
    public const string FullInstallerAssetName = "GhNvda-Setup.exe";

    /// <summary>Release asset name for the Light (framework-dependent) Inno Setup installer.</summary>
    public const string LightInstallerAssetName = "GhNvda-Light-Setup.exe";

    /// <summary>Checksum manifest published alongside both installers.</summary>
    public const string ChecksumsAssetName = "SHA256SUMS.txt";

    /// <summary>Marker file placed next to the app by the build pipeline to identify Light vs Full.</summary>
    public const string EditionMarkerFileName = "edition.txt";

    private readonly HttpClient _http;
    private readonly IAppLogger _logger;
    private readonly string _endpointUrl;
    private bool _disposed;

    /// <summary>Creates the update service over an optional test HTTP handler.</summary>
    public GitHubUpdateService(IAppLogger logger, HttpMessageHandler? handler = null, string? endpointUrl = null)
    {
        _logger = logger;
        _endpointUrl = string.IsNullOrWhiteSpace(endpointUrl) ? LatestReleaseApiUrl : endpointUrl;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromMinutes(10);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(GitHubEndpoints.UserAgent);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    /// <summary>The current application version from assembly metadata.</summary>
    public static Version CurrentVersion => ParseTagToVersion(InstallerPaths.ProductVersion) ?? new Version(0, 4, 0);

    /// <summary>Returns the localized Arabic label for an edition.</summary>
    public static string EditionLabel(AppEdition edition) =>
        edition == AppEdition.Light ? Ar.Update.Edition.Light : Ar.Update.Edition.Full;

    /// <summary>Returns the expected GitHub Release installer filename for an edition.</summary>
    public static string AssetNameFor(AppEdition edition) =>
        edition == AppEdition.Light ? LightInstallerAssetName : FullInstallerAssetName;

    /// <summary>
    /// Detects whether this installation is Light or Full by reading <c>edition.txt</c>, falling back
    /// to checking whether <c>coreclr.dll</c> is bundled next to the executable.
    /// </summary>
    public static AppEdition DetectEdition(string? baseDirectory = null)
    {
        var directory = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;

        try
        {
            var markerPath = Path.Combine(directory, EditionMarkerFileName);
            if (File.Exists(markerPath))
            {
                var marker = File.ReadAllText(markerPath).Trim();
                if (string.Equals(marker, "light", StringComparison.OrdinalIgnoreCase))
                {
                    return AppEdition.Light;
                }

                if (string.Equals(marker, "full", StringComparison.OrdinalIgnoreCase))
                {
                    return AppEdition.Full;
                }
            }

            return File.Exists(Path.Combine(directory, "coreclr.dll"))
                ? AppEdition.Full
                : AppEdition.Light;
        }
        catch
        {
            return AppEdition.Light;
        }
    }

    /// <summary>Checks GitHub Releases for a newer version matching <paramref name="edition"/>.</summary>
    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        Version currentVersion,
        AppEdition edition,
        CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _endpointUrl);
            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Failed(edition, currentVersion, "Update.Status.NoReleases");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Failed(edition, currentVersion, "Update.Status.Failed");
            }

            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var parsed = ParseLatestReleaseJson(json, currentVersion, edition);

            if (parsed.Succeeded)
            {
                if (parsed.IsUpdateAvailable && parsed.LatestVersion is { } latest)
                {
                    _logger.Info(LogOperations.UpdateCheck, LogMessages.UpdateAvailable, FormatVersion(latest));
                }
                else
                {
                    _logger.Info(LogOperations.UpdateCheck, LogMessages.UpdateChecked);
                }
            }

            return parsed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.Error(LogOperations.UpdateCheck, exception);
            return Failed(edition, currentVersion, "Update.Status.Failed");
        }
    }

    /// <summary>Parses a GitHub latest-release JSON payload and selects the matching edition asset.</summary>
    public static UpdateCheckResult ParseLatestReleaseJson(string json, Version currentVersion, AppEdition edition)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString()?.Trim() ?? string.Empty : string.Empty;
            var title = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString()?.Trim() ?? tag : tag;
            var body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString()?.Trim() ?? string.Empty : string.Empty;
            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString()?.Trim() ?? string.Empty : string.Empty;

            DateTimeOffset? publishedAt = null;
            if (root.TryGetProperty("published_at", out var pubProp)
                && DateTimeOffset.TryParse(pubProp.GetString(), out var parsedDate))
            {
                publishedAt = parsedDate;
            }

            var latestVersion = ParseTagToVersion(tag);
            if (latestVersion is null)
            {
                return Failed(edition, currentVersion, "Update.Status.Failed");
            }

            var preferredAsset = AssetNameFor(edition);
            var assetName = string.Empty;
            var assetUrl = string.Empty;
            long assetSize = 0;
            string? checksumUrl = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString()?.Trim() ?? string.Empty : string.Empty;
                    var downloadUrl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString()?.Trim() ?? string.Empty : string.Empty;
                    var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var parsedSize) ? parsedSize : 0;

                    if (string.Equals(name, ChecksumsAssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        checksumUrl = downloadUrl;
                    }
                    else if (string.Equals(name, preferredAsset, StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = name;
                        assetUrl = downloadUrl;
                        assetSize = size;
                    }
                }
            }

            var isNewer = CompareNormalizedVersions(latestVersion, currentVersion) > 0;
            if (!isNewer)
            {
                return new UpdateCheckResult(
                    Succeeded: true,
                    IsUpdateAvailable: false,
                    Edition: edition,
                    CurrentVersion: currentVersion,
                    LatestVersion: latestVersion,
                    LatestTag: tag,
                    ReleaseTitle: title,
                    ReleaseNotes: body,
                    PublishedAt: publishedAt,
                    ReleasePageUrl: htmlUrl,
                    AssetFileName: assetName,
                    AssetDownloadUrl: assetUrl,
                    AssetSizeBytes: assetSize,
                    ChecksumFileUrl: checksumUrl,
                    StatusKey: "Update.Status.UpToDate",
                    StatusArguments: new[] { FormatVersion(currentVersion) });
            }

            if (string.IsNullOrWhiteSpace(assetUrl))
            {
                return new UpdateCheckResult(
                    Succeeded: true,
                    IsUpdateAvailable: true,
                    Edition: edition,
                    CurrentVersion: currentVersion,
                    LatestVersion: latestVersion,
                    LatestTag: tag,
                    ReleaseTitle: title,
                    ReleaseNotes: body,
                    PublishedAt: publishedAt,
                    ReleasePageUrl: htmlUrl,
                    AssetFileName: string.Empty,
                    AssetDownloadUrl: string.Empty,
                    AssetSizeBytes: 0,
                    ChecksumFileUrl: checksumUrl,
                    StatusKey: "Update.Status.NoAsset",
                    StatusArguments: Array.Empty<string>());
            }

            return new UpdateCheckResult(
                Succeeded: true,
                IsUpdateAvailable: true,
                Edition: edition,
                CurrentVersion: currentVersion,
                LatestVersion: latestVersion,
                LatestTag: tag,
                ReleaseTitle: title,
                ReleaseNotes: body,
                PublishedAt: publishedAt,
                ReleasePageUrl: htmlUrl,
                AssetFileName: assetName,
                AssetDownloadUrl: assetUrl,
                AssetSizeBytes: assetSize,
                ChecksumFileUrl: checksumUrl,
                StatusKey: "Update.Status.Available",
                StatusArguments: new[] { FormatVersion(latestVersion), FormatVersion(currentVersion) });
        }
        catch (JsonException)
        {
            return Failed(edition, currentVersion, "Update.Status.Failed");
        }
    }

    /// <summary>Downloads the installer to a fresh temp folder and verifies its SHA-256 hash when available.</summary>
    public async Task<UpdateDownloadResult> DownloadAndVerifyAsync(
        UpdateCheckResult update,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (string.IsNullOrWhiteSpace(update.AssetDownloadUrl) || string.IsNullOrWhiteSpace(update.AssetFileName))
        {
            return new UpdateDownloadResult(false, null, "Update.Status.NoAsset");
        }

        var folder = Path.Combine(Path.GetTempPath(), "GhNvda-Update-" + Guid.NewGuid().ToString("N"));
        var targetPath = Path.Combine(folder, Path.GetFileName(update.AssetFileName));

        try
        {
            Directory.CreateDirectory(folder);

            using (var response = await _http.GetAsync(update.AssetDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    TryDeleteDirectory(folder);
                    return new UpdateDownloadResult(false, null, "Update.Status.Failed");
                }

                var total = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;
                await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var output = File.Create(targetPath);

                var buffer = new byte[81920];
                long received = 0;
                int read;

                while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    progress?.Report(new UpdateDownloadProgress(received, total));
                }
            }

            if (!string.IsNullOrWhiteSpace(update.ChecksumFileUrl))
            {
                using var sumResponse = await _http.GetAsync(update.ChecksumFileUrl, ct).ConfigureAwait(false);
                if (sumResponse.IsSuccessStatusCode)
                {
                    var checksumText = await sumResponse.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    var expected = ParseSha256ForFile(checksumText, update.AssetFileName);

                    if (!string.IsNullOrWhiteSpace(expected))
                    {
                        var actual = ComputeFileSha256(targetPath);
                        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                        {
                            TryDeleteDirectory(folder);
                            return new UpdateDownloadResult(false, null, "Update.Status.HashMismatch");
                        }
                    }
                }
            }

            return new UpdateDownloadResult(true, targetPath, "Update.Status.Launching");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDeleteDirectory(folder);
            throw;
        }
        catch (Exception exception)
        {
            _logger.Error(LogOperations.UpdateDownload, exception);
            TryDeleteDirectory(folder);
            return new UpdateDownloadResult(false, null, "Update.Status.Failed");
        }
    }

    /// <summary>Launches the downloaded Inno Setup installer in silent upgrade mode with automatic relaunch.</summary>
    public static bool LaunchSilentUpgrade(string downloadedSetupPath)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(downloadedSetupPath))
        {
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = downloadedSetupPath,
                UseShellExecute = true,
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /LAUNCHAFTER",
            };

            Process.Start(startInfo);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Parses a release tag like <c>v0.5.0</c> into a <see cref="Version"/>.</summary>
    public static Version? ParseTagToVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return null;
        }

        var clean = tag.Trim().TrimStart('v', 'V');
        var dash = clean.IndexOf('-');
        if (dash > 0)
        {
            clean = clean[..dash];
        }

        return Version.TryParse(clean, out var parsed) ? parsed : null;
    }

    /// <summary>Compares two versions normalizing missing Build numbers to 0.</summary>
    public static int CompareNormalizedVersions(Version left, Version right)
    {
        var a = new Version(Math.Max(0, left.Major), Math.Max(0, left.Minor), Math.Max(0, left.Build));
        var b = new Version(Math.Max(0, right.Major), Math.Max(0, right.Minor), Math.Max(0, right.Build));
        return a.CompareTo(b);
    }

    /// <summary>Formats a version cleanly as Major.Minor.Build using Latin digits.</summary>
    public static string FormatVersion(Version version) =>
        $"{Math.Max(0, version.Major)}.{Math.Max(0, version.Minor)}.{Math.Max(0, version.Build)}";

    /// <summary>Extracts the 64-hex SHA-256 hash matching <paramref name="targetFileName"/> from a checksum file.</summary>
    public static string? ParseSha256ForFile(string checksumText, string targetFileName)
    {
        if (string.IsNullOrWhiteSpace(checksumText) || string.IsNullOrWhiteSpace(targetFileName))
        {
            return null;
        }

        foreach (var rawLine in checksumText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            var hash = parts[0].Trim();
            var fileName = Path.GetFileName(parts[^1].Trim().TrimStart('*'));

            if (hash.Length == 64 && string.Equals(fileName, targetFileName, StringComparison.OrdinalIgnoreCase))
            {
                return hash;
            }
        }

        return null;
    }

    /// <summary>Computes the uppercase hex SHA-256 hash of a file on disk.</summary>
    public static string ComputeFileSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _http.Dispose();
    }

    private static UpdateCheckResult Failed(AppEdition edition, Version currentVersion, string statusKey) =>
        new(
            Succeeded: false,
            IsUpdateAvailable: false,
            Edition: edition,
            CurrentVersion: currentVersion,
            LatestVersion: null,
            LatestTag: string.Empty,
            ReleaseTitle: string.Empty,
            ReleaseNotes: string.Empty,
            PublishedAt: null,
            ReleasePageUrl: string.Empty,
            AssetFileName: string.Empty,
            AssetDownloadUrl: string.Empty,
            AssetSizeBytes: 0,
            ChecksumFileUrl: null,
            StatusKey: statusKey,
            StatusArguments: Array.Empty<string>());

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }
}
