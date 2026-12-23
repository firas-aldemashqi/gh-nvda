using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace GhNvda.Services.Assistant;

/// <summary>
/// The Copilot runtime bundle: which release it comes from, which platform's asset this machine needs,
/// and where it is installed. The version and the platform are facts, not preferences.
/// </summary>
public sealed record CopilotRuntimeRelease(string Version, string Platform, string AssetName)
{
    /// <summary>The release that carries this bundle. Public, so no token is needed to fetch it.</summary>
    public string ReleaseUrl => "https://github.com/github/copilot-cli/releases/download/v" + Version;

    /// <summary>The archive itself.</summary>
    public string AssetUrl => ReleaseUrl + "/" + AssetName;

    /// <summary>The checksums published beside the archive.</summary>
    public string ChecksumsUrl => ReleaseUrl + "/SHA256SUMS.txt";
}

/// <summary>What the dialog tells the user before anything is downloaded.</summary>
public sealed record CopilotRuntimeSizes(long? Download, long? Installed);

/// <summary>One progress report while the bundle downloads and unpacks.</summary>
public sealed record CopilotRuntimeProgress(CopilotRuntimeStage Stage, int Percent, long Received, long? Total);

/// <summary>Where a bundle install has got to.</summary>
public enum CopilotRuntimeStage
{
    /// <summary>Fetching the archive.</summary>
    Downloading,

    /// <summary>Checking the archive against the published checksum.</summary>
    Verifying,

    /// <summary>Writing the files out.</summary>
    Extracting,

    /// <summary>Finished.</summary>
    Done,
}

/// <summary>
/// Installs the Copilot runtime bundle on demand, the way the user asked for: nothing at build time,
/// nothing in the app folder, one download the first time he chooses Copilot, kept under his own
/// AppData for the next time.
///
/// The build side of this is the package property <c>CopilotSkipCliDownload=true</c>, which stops the
/// SDK's own MSBuild targets from fetching the bundle into the build output. The runtime side is the
/// folder this class fills, which the provider then points the SDK at.
///
/// The two sizes the confirmation shows are read from the release, never from the catalog: the
/// archive's own <c>Content-Length</c> for the download, and the size the gzip stream itself reports for
/// its uncompressed contents. When either cannot be read the value stays null and the screen says the
/// size is unknown, rather than showing a number this code invented.
/// </summary>
public sealed class CopilotRuntimeInstaller
{
    /// <summary>The platform folder name the SDK uses, which is the Node convention and not the .NET RID.</summary>
    public const string WindowsPlatform = "win32-x64";

    private const string PackagePrefix = "package/";
    private const string TemporaryExtension = ".part";

    private readonly HttpClient _http;
    private readonly string _root;

    /// <summary>Creates the installer for one release, installing under one folder.</summary>
    public CopilotRuntimeInstaller(HttpClient http, CopilotRuntimeRelease release, string root)
    {
        _http = http;
        Release = release;
        _root = root;
    }

    /// <summary>The release this installer fetches.</summary>
    public CopilotRuntimeRelease Release { get; }

    /// <summary>Where the bundle is installed: one folder per version and platform.</summary>
    public string InstallFolder => Path.Combine(_root, Release.Version, Release.Platform);

    /// <summary>
    /// The path the SDK is pointed at: the runtime entrypoint, whose adjacent <c>runtime.node</c> is
    /// the library the in-process host loads. Null until the bundle is installed and complete.
    /// </summary>
    public string? RuntimePath
    {
        get
        {
            var entry = Path.Combine(InstallFolder, "prebuilds", Release.Platform, "copilot-runtime.exe");
            var library = Path.Combine(InstallFolder, "prebuilds", Release.Platform, "runtime.node");

            return File.Exists(entry) && File.Exists(library) && File.Exists(CompleteMarker) ? entry : null;
        }
    }

    /// <summary>True when a complete bundle is already installed.</summary>
    public bool IsInstalled => RuntimePath is not null;

    private string CompleteMarker => Path.Combine(InstallFolder, ".complete");

    /// <summary>
    /// Reads the two sizes the confirmation dialog shows. Both are optional: a size that cannot be read
    /// stays null, and the screen says so instead of guessing.
    /// </summary>
    public async Task<CopilotRuntimeSizes> MeasureAsync(CancellationToken ct)
    {
        var download = await MeasureDownloadAsync(ct).ConfigureAwait(false);
        var installed = await MeasureInstalledAsync(ct).ConfigureAwait(false);

        return new CopilotRuntimeSizes(download, installed);
    }

    /// <summary>
    /// Downloads, verifies and unpacks the bundle. The order is deliberate: nothing is written into the
    /// install folder until the archive's checksum matches the one the release publishes.
    /// </summary>
    public async Task InstallAsync(IProgress<CopilotRuntimeProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(_root);

        var archive = InstallFolder + ".tgz" + TemporaryExtension;
        Directory.CreateDirectory(Path.GetDirectoryName(archive)!);

        try
        {
            var total = await MeasureDownloadAsync(ct).ConfigureAwait(false);

            await DownloadAsync(archive, total, progress, ct).ConfigureAwait(false);

            progress?.Report(new CopilotRuntimeProgress(CopilotRuntimeStage.Verifying, 0, 0, null));
            await VerifyAsync(archive, ct).ConfigureAwait(false);

            progress?.Report(new CopilotRuntimeProgress(CopilotRuntimeStage.Extracting, 0, 0, null));
            Extract(archive);

            await File.WriteAllTextAsync(CompleteMarker, Release.Version, ct).ConfigureAwait(false);
            progress?.Report(new CopilotRuntimeProgress(CopilotRuntimeStage.Done, 100, 0, null));
        }
        finally
        {
            TryDelete(archive);
        }
    }

    private async Task<long?> MeasureDownloadAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, Release.AssetUrl);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

            return response.IsSuccessStatusCode ? response.Content.Headers.ContentLength : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// The uncompressed size, read from the archive itself: the last four bytes of a gzip stream are its
    /// uncompressed length. It is fetched with a four-byte range request, so measuring costs nothing.
    /// The number is the size of the tar stream rather than of the extracted files, which differ by the
    /// tar headers and padding; it is the archive's own figure and it is labelled as the archive's.
    /// </summary>
    private async Task<long?> MeasureInstalledAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Release.AssetUrl);
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(null, 4);

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var tail = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);

            return tail.Length == 4 ? BitConverter.ToUInt32(tail, 0) : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    private async Task DownloadAsync(string path, long? total, IProgress<CopilotRuntimeProgress>? progress, CancellationToken ct)
    {
        HttpResponseMessage response;

        try
        {
            response = await _http
                .GetAsync(Release.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new AiProviderException(new AiFailure(AiFailureKind.Network, null, exception.Message));
        }

        using var _ = response;

        if (!response.IsSuccessStatusCode)
        {
            throw new AiProviderException(new AiFailure(AiFailureKind.Network, (int)response.StatusCode));
        }

        var length = response.Content.Headers.ContentLength ?? total;

        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var destination = File.Create(path);

        var buffer = new byte[81920];
        long received = 0;
        var lastPercent = -1;

        while (true)
        {
            var read = await source.ReadAsync(buffer, ct).ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            received += read;

            var percent = length is { } size and > 0 ? (int)(received * 100 / size) : 0;

            if (percent != lastPercent)
            {
                lastPercent = percent;
                progress?.Report(new CopilotRuntimeProgress(CopilotRuntimeStage.Downloading, percent, received, length));
            }
        }
    }

    /// <summary>Checks the archive against the checksum the release publishes beside it.</summary>
    private async Task VerifyAsync(string archive, CancellationToken ct)
    {
        var expected = await ExpectedChecksumAsync(ct).ConfigureAwait(false);

        if (expected is null)
        {
            // No published checksum means nothing to compare with. Refusing is the honest answer: an
            // archive that cannot be verified is not installed silently.
            throw new AiProviderException(new AiFailure(AiFailureKind.Network, null, "No checksum for " + Release.AssetName));
        }

        await using var stream = File.OpenRead(archive);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));

        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new AiProviderException(new AiFailure(AiFailureKind.InvalidRequest, null, "Checksum mismatch"));
        }
    }

    private async Task<string?> ExpectedChecksumAsync(CancellationToken ct)
    {
        var text = await _http.GetStringAsync(Release.ChecksumsUrl, ct).ConfigureAwait(false);

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 2 && parts[1].TrimStart('*').Trim() == Release.AssetName)
            {
                return parts[0];
            }
        }

        return null;
    }

    /// <summary>
    /// Unpacks the archive into the install folder. Every entry is checked before it is written: a rooted
    /// path or a <c>..</c> segment is refused, and the resolved path must still sit under the folder.
    /// The voice assets and the Node launcher are skipped, exactly as the SDK's own targets skip them.
    /// </summary>
    private void Extract(string archive)
    {
        var root = Path.GetFullPath(InstallFolder);
        Directory.CreateDirectory(root);

        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);

        while (reader.GetNextEntry() is { } entry)
        {
            var name = entry.Name.Replace('\\', '/');

            if (!name.StartsWith(PackagePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var relative = name[PackagePrefix.Length..];

            if (relative.Length == 0 || IsSkipped(relative))
            {
                continue;
            }

            var destination = Path.GetFullPath(Path.Combine(root, relative));

            if (!destination.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new AiProviderException(new AiFailure(AiFailureKind.InvalidRequest, null, "Unsafe archive entry"));
            }

            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            var folder = Path.GetDirectoryName(destination);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    private static bool IsSkipped(string relative)
    {
        var name = Path.GetFileName(relative);

        return name.StartsWith("copilot-voice", StringComparison.Ordinal)
            || name.StartsWith("copilot-node", StringComparison.Ordinal)
            || relative.Contains("mediaremote-adapter", StringComparison.Ordinal);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A leftover temporary archive is cleaned up by the next install.
        }
    }
}

/// <summary>
/// The one place a Copilot tool call is allowed or refused. This batch is text only, so every call is
/// refused, and the refusal is built here rather than taken from the SDK: the package's public
/// <c>PermissionHandler</c> offers only <c>ApproveAll</c>, which is exactly the wrong default for a
/// reader who cannot see what a tool is about to do.
///
/// The later agentic batch opens this gate deliberately: one allow list of tool names, each with the
/// argument shape it may carry, and the same refusal for everything else.
/// </summary>
public static class CopilotToolGate
{
    /// <summary>True while this build refuses every tool call. It is a constant, not a setting, on purpose.</summary>
    public const bool TextOnly = true;

    /// <summary>
    /// Decides one tool call. Every call is refused in this batch, with a reason a developer can read in
    /// the log; nothing the model asks for reaches the machine.
    /// </summary>
    public static bool Allows(string? toolName) => !TextOnly && !string.IsNullOrWhiteSpace(toolName);

    /// <summary>The reason recorded when a call is refused.</summary>
    public static string RefusalReason(string? toolName) =>
        "The assistant is text only in this build, so the tool call '" + (toolName ?? "unknown") + "' was refused.";
}
