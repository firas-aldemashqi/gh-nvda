using System.Net;
using System.Security.Cryptography;
using System.Text;
using GhNvda.Services.Updates;
using Xunit;

namespace GhNvda.Tests;

public class UpdateServiceTests
{
    private const string SampleReleaseJson = """
        {
          "tag_name": "v0.6.0",
          "name": "GhNvda v0.6.0",
          "body": "تحسينات جديدة",
          "html_url": "https://github.com/firas-aldemashqi/gh-nvda/releases/tag/v0.6.0",
          "published_at": "2026-12-31T12:00:00Z",
          "assets": [
            {
              "name": "GhNvda-Light-Setup.exe",
              "browser_download_url": "https://example.invalid/GhNvda-Light-Setup.exe",
              "size": 4194304
            },
            {
              "name": "GhNvda-Setup.exe",
              "browser_download_url": "https://example.invalid/GhNvda-Setup.exe",
              "size": 67108864
            },
            {
              "name": "SHA256SUMS.txt",
              "browser_download_url": "https://example.invalid/SHA256SUMS.txt",
              "size": 180
            }
          ]
        }
        """;

    [Fact]
    public void DetectEditionReadsEditionMarkerAndFallsBackToCoreClr()
    {
        using var dir = new TempFolder();

        Assert.Equal(AppEdition.Light, GitHubUpdateService.DetectEdition(dir.Path));

        File.WriteAllText(Path.Combine(dir.Path, "coreclr.dll"), string.Empty);
        Assert.Equal(AppEdition.Full, GitHubUpdateService.DetectEdition(dir.Path));

        File.WriteAllText(Path.Combine(dir.Path, GitHubUpdateService.EditionMarkerFileName), "light");
        Assert.Equal(AppEdition.Light, GitHubUpdateService.DetectEdition(dir.Path));

        File.WriteAllText(Path.Combine(dir.Path, GitHubUpdateService.EditionMarkerFileName), "full");
        Assert.Equal(AppEdition.Full, GitHubUpdateService.DetectEdition(dir.Path));
    }

    [Fact]
    public void ParseLatestReleaseMatchesLightEditionAsset()
    {
        var result = GitHubUpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(0, 5, 0), AppEdition.Light);

        Assert.True(result.Succeeded);
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal(GitHubUpdateService.LightInstallerAssetName, result.AssetFileName);
        Assert.Equal("https://example.invalid/GhNvda-Light-Setup.exe", result.AssetDownloadUrl);
        Assert.Equal("https://example.invalid/SHA256SUMS.txt", result.ChecksumFileUrl);
    }

    [Fact]
    public void ParseLatestReleaseMatchesFullEditionAsset()
    {
        var result = GitHubUpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(0, 5, 0), AppEdition.Full);

        Assert.True(result.Succeeded);
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal(GitHubUpdateService.FullInstallerAssetName, result.AssetFileName);
        Assert.Equal("https://example.invalid/GhNvda-Setup.exe", result.AssetDownloadUrl);
    }

    [Fact]
    public void ParseLatestReleaseReportsUpToDateWhenVersionMatches()
    {
        var result = GitHubUpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(0, 6, 0), AppEdition.Light);

        Assert.True(result.Succeeded);
        Assert.False(result.IsUpdateAvailable);
        Assert.Equal("Update.Status.UpToDate", result.StatusKey);
    }

    [Fact]
    public void ParseSha256ExtractsMatchingFileHash()
    {
        var hashLight = new string('A', 64);
        var hashFull = new string('B', 64);
        var text = $"{hashLight}  GhNvda-Light-Setup.exe\n{hashFull}  GhNvda-Setup.exe\n";

        Assert.Equal(hashLight, GitHubUpdateService.ParseSha256ForFile(text, "GhNvda-Light-Setup.exe"));
        Assert.Equal(hashFull, GitHubUpdateService.ParseSha256ForFile(text, "GhNvda-Setup.exe"));
        Assert.Null(GitHubUpdateService.ParseSha256ForFile(text, "Missing.exe"));
    }

    [Fact]
    public async Task DownloadAndVerifyAcceptsMatchingHashAndRejectsMismatch()
    {
        var payload = Encoding.UTF8.GetBytes("installer-binary-payload-v0.6.0");
        var goodHash = Convert.ToHexString(SHA256.HashData(payload));
        var badHash = new string('0', 64);

        var check = GitHubUpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(0, 5, 0), AppEdition.Light);
        var logger = new FakeLogger();

        using (var okHandler = new StubHttpMessageHandler())
        {
            okHandler.ReplyBytes(HttpStatusCode.OK, payload, payload.Length);
            okHandler.Reply(HttpStatusCode.OK, $"{goodHash}  GhNvda-Light-Setup.exe\n");

            using var updater = new GitHubUpdateService(logger, okHandler);
            var okResult = await updater.DownloadAndVerifyAsync(check, null, CancellationToken.None);

            Assert.True(okResult.Succeeded);
            Assert.NotNull(okResult.FilePath);
            Assert.True(File.Exists(okResult.FilePath!));

            Directory.Delete(Path.GetDirectoryName(okResult.FilePath!)!, recursive: true);
        }

        using (var badHandler = new StubHttpMessageHandler())
        {
            badHandler.ReplyBytes(HttpStatusCode.OK, payload, payload.Length);
            badHandler.Reply(HttpStatusCode.OK, $"{badHash}  GhNvda-Light-Setup.exe\n");

            using var updater = new GitHubUpdateService(logger, badHandler);
            var badResult = await updater.DownloadAndVerifyAsync(check, null, CancellationToken.None);

            Assert.False(badResult.Succeeded);
            Assert.Null(badResult.FilePath);
            Assert.Equal("Update.Status.HashMismatch", badResult.StatusKey);
        }
    }
}
