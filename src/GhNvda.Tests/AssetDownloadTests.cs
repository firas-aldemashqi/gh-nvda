using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Releases;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The download path: what the app asks GitHub for, what it does with the answer, and what it leaves on
/// the disk. Every case here is one a person can hit: a redirect to a storage host, a file that arrives
/// short, a name the file system refuses, a cancelled download, a repository whose file is gone.
/// </summary>
public class AssetDownloadTests
{
    private static readonly byte[] Payload = CreatePayload(1000);

    [Fact]
    public async Task ADownloadWritesTheFileAndSaysWhereItWent()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, Payload);
        var downloader = Create(folder.Path, handler);
        var progress = new RecordingProgress<long>();

        var result = await downloader.DownloadAsync(Request(1000), progress, CancellationToken.None);

        Assert.True(File.Exists(result.FilePath));
        Assert.Equal(Payload, await File.ReadAllBytesAsync(result.FilePath));
        Assert.Equal(1000, result.BytesWritten);

        // The folder says which repository it came from, so two projects that ship setup.exe never
        // land on top of each other.
        Assert.Contains("octocat-hello-world", result.FilePath, StringComparison.Ordinal);
        Assert.EndsWith("setup.exe", result.FilePath, StringComparison.Ordinal);

        // The bytes arrive in order and finish at the whole file.
        Assert.NotEmpty(progress.Reported);
        Assert.Equal(1000, progress.Reported[^1]);
        Assert.Equal(progress.Reported.OrderBy(value => value), progress.Reported);
    }

    [Fact]
    public async Task TheTokenIsSentToGitHubAndTheRequestAsksForTheBinary()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, Payload);
        var downloader = Create(folder.Path, handler);

        await downloader.DownloadAsync(Request(1000), null, CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal("Bearer gho_stub_token", request.Authorization);
        Assert.Equal("application/octet-stream", request.Accept);
        Assert.Equal("https://api.github.com/repos/o/r/releases/assets/1", request.Uri);
    }

    [Fact]
    public async Task ARedirectIsFollowedWithoutCarryingTheTokenToTheStorageHost()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler()
            .Redirect("https://objects.githubusercontent.example/signed/file")
            .Reply(HttpStatusCode.OK, Payload);

        var downloader = Create(folder.Path, handler);

        var result = await downloader.DownloadAsync(Request(1000), null, CancellationToken.None);

        Assert.True(File.Exists(result.FilePath));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://objects.githubusercontent.example/signed/file", handler.Requests[1].Uri);
        Assert.Null(handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task AShortFileIsAFailureAndLeavesNothingBehind()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, new byte[400]);
        var downloader = Create(folder.Path, handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);

        var files = Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories);
        Assert.Empty(files);
    }

    [Fact]
    public async Task AMissingFileFailsAsNotFound()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.NotFound, """{"message":"Not Found"}""");
        var downloader = Create(folder.Path, handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.NotFound, failure.Error.Kind);
    }

    [Fact]
    public async Task ARejectedTokenFailsAsAuth()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}""");
        var downloader = Create(folder.Path, handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);
    }

    [Fact]
    public async Task ATokenThatCannotBeReadFailsBeforeAnyRequest()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler();
        var downloader = Create(folder.Path, handler, new StubTokenProvider(null));

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ATransportFailureFailsAsNetwork()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().FailWith(new HttpRequestException("The connection was reset."));
        var downloader = Create(folder.Path, handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Network, failure.Error.Kind);
    }

    [Fact]
    public async Task ACancelledDownloadStopsAsACancellationAndLeavesNoFile()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, Payload);
        var downloader = Create(folder.Path, handler);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => downloader.DownloadAsync(Request(1000), null, cancellation.Token));

        Assert.Empty(Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ANameThatTriesToLeaveTheFolderStaysInsideIt()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, Payload);
        var downloader = Create(folder.Path, handler);

        var result = await downloader.DownloadAsync(Request(1000, "../../evil.exe"), null, CancellationToken.None);

        var root = Path.GetFullPath(folder.Path);
        Assert.StartsWith(root, Path.GetFullPath(result.FilePath), StringComparison.Ordinal);
        Assert.Equal("-..-evil.exe", Path.GetFileName(result.FilePath));
        Assert.False(File.Exists(Path.Combine(root, "..", "evil.exe")));
    }

    [Fact]
    public async Task ASecondDownloadOfTheSameNameDoesNotReplaceTheFirst()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler()
            .Reply(HttpStatusCode.OK, Payload)
            .Reply(HttpStatusCode.OK, Payload);

        var downloader = Create(folder.Path, handler);

        var first = await downloader.DownloadAsync(Request(1000), null, CancellationToken.None);
        var second = await downloader.DownloadAsync(Request(1000), null, CancellationToken.None);

        Assert.NotEqual(first.FilePath, second.FilePath);
        Assert.True(File.Exists(first.FilePath));
        Assert.True(File.Exists(second.FilePath));
        Assert.Equal("setup-2.exe", Path.GetFileName(second.FilePath));
    }

    [Fact]
    public async Task AFileWhoseSizeGitHubDoesNotReportIsStillSaved()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, Payload);
        var downloader = Create(folder.Path, handler);

        var result = await downloader.DownloadAsync(Request(0), null, CancellationToken.None);

        Assert.Equal(1000, result.BytesWritten);
        Assert.True(File.Exists(result.FilePath));
    }

    [Fact]
    public async Task ADownloadThatKeepsRedirectingGivesUpInsteadOfLooping()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler();

        for (var hop = 0; hop < 10; hop++)
        {
            handler.Redirect("https://objects.githubusercontent.example/again/" + hop);
        }

        var downloader = Create(folder.Path, handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
        Assert.True(handler.Requests.Count <= 6, "the downloader followed " + handler.Requests.Count + " redirects");
    }

    [Theory]
    [InlineData("setup.exe", "setup.exe")]
    [InlineData("release notes.txt", "release notes.txt")]
    [InlineData("a:b*c?.exe", "a-b-c-.exe")]
    [InlineData("", "asset")]
    [InlineData("..", "asset")]
    [InlineData("   ", "asset")]
    public void AnAssetNameBecomesANameTheFileSystemAccepts(string assetName, string expected)
    {
        Assert.Equal(expected, DownloadPaths.Safe(assetName));
    }

    [Fact]
    public void AVeryLongNameKeepsItsExtension()
    {
        var name = new string('a', 300) + ".exe";

        var safe = DownloadPaths.Safe(name);

        Assert.True(safe.Length <= 120, "length was " + safe.Length);
        Assert.EndsWith(".exe", safe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAssetWithNoAddressFailsWithASentenceInsteadOfAnException()
    {
        using var folder = new TempFolder();
        var handler = new DownloadHandler();
        var downloader = Create(folder.Path, handler);

        var request = new AssetDownloadRequest(
            "octocat",
            "hello-world",
            "v1.2.0",
            new ReleaseAsset("setup.exe", 1000, 0, string.Empty));

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(request, null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AFolderThatCannotBeWrittenFailsWithASentenceInsteadOfAnException()
    {
        using var folder = new TempFolder();

        // A file where the repository folder has to go: creating the folder fails, and the failure has
        // to arrive as a sentence the screen can show, not as an exception the window dies on.
        var blocker = Path.Combine(folder.Path, "octocat-hello-world");
        await File.WriteAllTextAsync(blocker, "not a folder");

        var handler = new DownloadHandler().Reply(HttpStatusCode.OK, Payload);
        var downloader = Create(folder.Path, handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => downloader.DownloadAsync(Request(1000), null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
    }

    private static byte[] CreatePayload(int length)
    {
        var bytes = new byte[length];

        for (var index = 0; index < length; index++)
        {
            bytes[index] = (byte)(index % 251);
        }

        return bytes;
    }

    private static AssetDownloadRequest Request(long size, string assetName = "setup.exe") =>
        new(
            "octocat",
            "hello-world",
            "v1.2.0",
            new ReleaseAsset(assetName, size, 3, "https://api.github.com/repos/o/r/releases/assets/1"));

    private static GitHubAssetDownloader Create(
        string root,
        DownloadHandler handler,
        StubTokenProvider? tokens = null) =>
        new(
            tokens ?? new StubTokenProvider(),
            root,
            new GitHubApiOptions { ApiBaseUrl = "https://api.github.com/" },
            handler);

    /// <summary>
    /// A handler that answers a download: a stream of bytes, a redirect, or a failure. It records what
    /// each request carried, because the token a redirect must not carry is the point of two tests here.
    /// </summary>
    private sealed class DownloadHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _replies = new();

        public List<RecordedRequest> Requests { get; } = new();

        public DownloadHandler Reply(HttpStatusCode status, byte[] content)
        {
            _replies.Enqueue(() =>
            {
                var response = new HttpResponseMessage(status)
                {
                    Content = new ByteArrayContent(content),
                };

                response.Content.Headers.ContentLength = content.Length;
                return response;
            });

            return this;
        }

        public DownloadHandler Reply(HttpStatusCode status, string body)
        {
            _replies.Enqueue(() =>
            {
                var response = new HttpResponseMessage(status)
                {
                    Content = new StringContent(body),
                };

                return response;
            });

            return this;
        }

        public DownloadHandler Redirect(string location)
        {
            _replies.Enqueue(() =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Redirect);
                response.Headers.Location = new Uri(location);
                return response;
            });

            return this;
        }

        public DownloadHandler FailWith(Exception exception)
        {
            _replies.Enqueue(() => throw exception);
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            Requests.Add(new RecordedRequest(
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(),
                request.Headers.Accept.ToString()));

            if (_replies.Count == 0)
            {
                throw new InvalidOperationException("No reply was queued for " + request.RequestUri);
            }

            return Task.FromResult(_replies.Dequeue()());
        }
    }

    private sealed record RecordedRequest(string Uri, string? Authorization, string Accept);
}
