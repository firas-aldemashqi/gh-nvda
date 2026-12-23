using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using GhNvda.Services.Assistant;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The on-demand Copilot runtime install: the two sizes the confirmation shows, the checksum gate, the
/// extraction, a cancel and a dropped connection. All of it runs against a stub, so the checks prove the
/// code rather than a connection to GitHub.
/// </summary>
public class CopilotRuntimeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghnvda-copilot-" + Guid.NewGuid().ToString("N"));

    private static readonly CopilotRuntimeRelease Release = new("1.0.129", "win32-x64", "github-copilot-1.0.129-win32-x64.tgz");

    [Fact]
    public async Task ReadsBothSizesFromTheReleaseItself()
    {
        var archive = BuildArchive(("package/prebuilds/win32-x64/copilot-runtime.exe", "runtime"));
        var tail = Tail(archive);
        var handler = new StubHttpMessageHandler()
            .Reply(HttpStatusCode.OK, "x", ("Content-Length", archive.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .Reply(HttpStatusCode.OK, tail);

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);
        var sizes = await installer.MeasureAsync(CancellationToken.None);

        Assert.Equal(archive.Length, sizes.Download);
        Assert.NotNull(sizes.Installed);
    }

    [Fact]
    public async Task AnUnreadableSizeStaysUnknown()
    {
        var handler = new StubHttpMessageHandler()
            .FailWith(new HttpRequestException("offline"))
            .FailWith(new HttpRequestException("offline"));

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);
        var sizes = await installer.MeasureAsync(CancellationToken.None);

        Assert.Null(sizes.Download);
        Assert.Null(sizes.Installed);
    }

    [Fact]
    public async Task InstallsTheBundleAndPointsAtItsRuntime()
    {
        var archive = BuildArchive(
            ("package/prebuilds/win32-x64/copilot-runtime.exe", "runtime"),
            ("package/prebuilds/win32-x64/runtime.node", "library"),
            ("package/prebuilds/win32-x64/copilot-voice", "skipped"));

        var handler = Queue(archive);

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);
        await installer.InstallAsync(null, CancellationToken.None);

        Assert.True(installer.IsInstalled);
        Assert.NotNull(installer.RuntimePath);
        Assert.EndsWith("copilot-runtime.exe", installer.RuntimePath, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(installer.InstallFolder, "prebuilds", "win32-x64", "copilot-voice")));
    }

    [Fact]
    public async Task RefusesAnArchiveWhoseChecksumDoesNotMatch()
    {
        var archive = BuildArchive(("package/prebuilds/win32-x64/copilot-runtime.exe", "runtime"));
        var handler = Queue(archive, checksum: new string('0', 64));

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);

        await Assert.ThrowsAsync<AiProviderException>(() => installer.InstallAsync(null, CancellationToken.None));
        Assert.False(installer.IsInstalled);
    }

    [Fact]
    public async Task ACancelledInstallLeavesNothingComplete()
    {
        var archive = BuildArchive(("package/prebuilds/win32-x64/copilot-runtime.exe", "runtime"));
        var handler = Queue(archive);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => installer.InstallAsync(null, cts.Token));
        Assert.False(installer.IsInstalled);
    }

    [Fact]
    public async Task ADroppedConnectionIsReportedAsANetworkFailure()
    {
        var handler = new StubHttpMessageHandler()
            .Reply(HttpStatusCode.OK, "x", ("Content-Length", "100"))
            .FailWith(new HttpRequestException("connection reset"));

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);

        var failure = await Assert.ThrowsAsync<AiProviderException>(() => installer.InstallAsync(null, CancellationToken.None));
        Assert.Equal(AiFailureKind.Network, failure.Failure.Kind);
    }

    [Fact]
    public async Task RefusesAnArchiveEntryThatEscapesTheInstallFolder()
    {
        var archive = BuildArchive(("package/../escaped.txt", "nope"));
        var handler = Queue(archive);

        var installer = new CopilotRuntimeInstaller(new HttpClient(handler), Release, _root);

        await Assert.ThrowsAsync<AiProviderException>(() => installer.InstallAsync(null, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(_root, "escaped.txt")));
    }

    [Fact]
    public void TheToolGateRefusesEveryCallInThisBuild()
    {
        Assert.False(CopilotToolGate.Allows("read_file"));
        Assert.False(CopilotToolGate.Allows("shell"));
        Assert.False(CopilotToolGate.Allows(null));
        Assert.Contains("read_file", CopilotToolGate.RefusalReason("read_file"), StringComparison.Ordinal);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    private static StubHttpMessageHandler Queue(byte[] archive, string? checksum = null)
    {
        var hash = checksum ?? Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        var text = Encoding.UTF8.GetBytes(hash + "  " + Release.AssetName + "\n");

        return new StubHttpMessageHandler()
            .ReplyBytes(HttpStatusCode.OK, Array.Empty<byte>(), archive.Length)
            .ReplyBytes(HttpStatusCode.OK, archive)
            .ReplyBytes(HttpStatusCode.OK, text);
    }

    /// <summary>Builds a real gzipped tar, so the extraction is exercised and not simulated.</summary>
    private static byte[] BuildArchive(params (string Name, string Body)[] entries)
    {
        using var output = new MemoryStream();

        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            using var writer = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true);

            foreach (var (name, body) in entries)
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(Encoding.UTF8.GetBytes(body)),
                };

                writer.WriteEntry(entry);
            }
        }

        return output.ToArray();
    }

    private static string Tail(byte[] archive) =>
        Encoding.Latin1.GetString(archive, archive.Length - 4, 4);
}
