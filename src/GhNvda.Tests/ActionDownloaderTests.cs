using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Actions;
using GhNvda.Services.Api;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The two Actions reads that leave the JSON API: a log, which arrives as plain text behind a redirect,
/// and an artifact, which arrives as a zip behind the same kind of redirect.
///
/// The tests are shaped like the responses GitHub documents: a 302 with a <c>Location</c> on
/// api.github.com, then the file itself on a storage host. Two things are checked every time because they
/// are the two ways this could go wrong without anyone noticing: the token must not travel to the storage
/// host, and a log longer than the app reads must say it was cut instead of ending without a word.
/// </summary>
public class ActionDownloaderTests
{
    private const string SignedLog = "https://pipelines.actions.example.test/signed/log";

    private const string SignedArchive = "https://pipelines.actions.example.test/signed/artifact";

    [Fact]
    public async Task TheLogOfAJobIsReadThroughTheRedirectAndTheTokenStopsAtTheApi()
    {
        var (downloader, handler) = Create();
        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedLog));
        handler.Reply(HttpStatusCode.OK, "Set up job\nRun tests\nBuild finished");

        var log = await downloader.ReadLogAsync(
            new ActionLogRequest("octocat", "hello-world", 7001, null),
            CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/repos/octocat/hello-world/actions/jobs/7001/logs", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("Bearer", handler.Requests[0].Header("Authorization") ?? string.Empty, StringComparison.Ordinal);
        Assert.Null(handler.Requests[1].Header("Authorization"));

        Assert.False(log.Truncated);
        Assert.Contains("Run tests", log.Text, StringComparison.Ordinal);
        Assert.Contains("Build finished", log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLogOfOneStepAddressesThatStepOfThatJob()
    {
        var (downloader, handler) = Create();
        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedLog));
        handler.Reply(HttpStatusCode.OK, "step output");

        await downloader.ReadLogAsync(
            new ActionLogRequest("octocat", "hello-world", 7001, 3),
            CancellationToken.None);

        Assert.EndsWith(
            "/repos/octocat/hello-world/actions/jobs/7001/steps/3/logs",
            handler.Requests[0].Uri.AbsolutePath,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALogLongerThanTheAppReadsIsReportedAsTruncated()
    {
        var (downloader, handler) = Create();

        var body = new string('x', GitHubActionDownloader.MaxLogBytes + 1024);

        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedLog));
        handler.Reply(HttpStatusCode.OK, body);

        var log = await downloader.ReadLogAsync(
            new ActionLogRequest("octocat", "hello-world", 7001, null),
            CancellationToken.None);

        Assert.True(log.Truncated);
        Assert.Equal(GitHubActionDownloader.MaxLogBytes, log.BytesRead);
        Assert.Equal(GitHubActionDownloader.MaxLogBytes, log.Text.Length);
    }

    [Fact]
    public async Task ALogWithAByteOrderMarkDoesNotStartWithIt()
    {
        var (downloader, handler) = Create();
        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedLog));
        handler.Reply(HttpStatusCode.OK, "\uFEFFBuild started");

        var log = await downloader.ReadLogAsync(
            new ActionLogRequest("octocat", "hello-world", 7001, null),
            CancellationToken.None);

        Assert.StartsWith("Build started", log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnArtifactIsSavedUnderItsRepositoryWithAZipName()
    {
        using var folder = new TempFolder();

        var (downloader, handler) = Create(folder.Path);

        var bytes = new byte[] { 1, 2, 3, 4, 5 };

        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedArchive));
        handler.ReplyBytes(HttpStatusCode.OK, bytes, bytes.Length);

        var result = await downloader.DownloadArtifactAsync(
            new ActionArtifactRequest("octocat", "hello-world", Artifact()),
            progress: null,
            CancellationToken.None);

        Assert.Equal(5, result.BytesWritten);
        Assert.True(File.Exists(result.FilePath));
        Assert.EndsWith("screenshots.zip", result.FilePath, StringComparison.Ordinal);
        Assert.Contains("octocat-hello-world", result.FilePath, StringComparison.Ordinal);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(result.FilePath));

        Assert.EndsWith("/repos/octocat/hello-world/actions/artifacts/8001/zip", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Null(handler.Requests[1].Header("Authorization"));
    }

    [Fact]
    public async Task AnArtifactWhoseLifeHasEndedFailsAsNotFoundAndLeavesNoFile()
    {
        using var folder = new TempFolder();

        var (downloader, handler) = Create(folder.Path);

        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedArchive));
        handler.Reply(HttpStatusCode.Gone, """{"message":"Artifact has expired"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadArtifactAsync(
                new ActionArtifactRequest("octocat", "hello-world", Artifact()),
                progress: null,
                CancellationToken.None));

        Assert.Equal(GitHubErrorKind.NotFound, failure.Error.Kind);

        var files = Directory.Exists(folder.Path)
            ? Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories)
            : Array.Empty<string>();

        Assert.Empty(files);
    }

    [Fact]
    public async Task ADownloadThatFailsOnTheStorageHostIsReportedWithItsKind()
    {
        var (downloader, handler) = Create();

        handler.Reply(HttpStatusCode.Found, string.Empty, ("Location", SignedLog));
        handler.Reply(HttpStatusCode.Forbidden, """{"message":"Forbidden"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.ReadLogAsync(
                new ActionLogRequest("octocat", "hello-world", 7001, null),
                CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Permission, failure.Error.Kind);
    }

    [Fact]
    public async Task ARedirectWithNoLocationIsAFailureAndNotAnEmptyLog()
    {
        var (downloader, handler) = Create();

        handler.Reply(HttpStatusCode.Found);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.ReadLogAsync(
                new ActionLogRequest("octocat", "hello-world", 7001, null),
                CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
    }

    private static WorkflowArtifact Artifact() =>
        new(8001, "screenshots", 5, false, null, null, "https://api.github.com/repos/octocat/hello-world/actions/artifacts/8001/zip");

    private static (GitHubActionDownloader Downloader, StubHttpMessageHandler Handler) Create(string? downloadRoot = null)
    {
        var handler = new StubHttpMessageHandler();

        var downloader = new GitHubActionDownloader(
            new StubTokenProvider(),
            downloadRoot ?? Path.Combine(Path.GetTempPath(), "ghnvda-actions-" + Guid.NewGuid().ToString("n")),
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler);

        return (downloader, handler);
    }
}
