using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Releases;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The write side of the releases: creating a release, editing one, deleting one, and sending a file to
/// one. Every test reads the request that was actually built, so a wrong address, a wrong field name or a
/// missing header fails here instead of against the live service.
/// </summary>
public class ReleaseWriteServiceTests
{
    private const string CreatedReply = """
    {"id":77,"tag_name":"v1.3.0","name":"1.3.0","body":"ما تغيّر","draft":true,"prerelease":true,
     "published_at":null,"created_at":"2026-12-23T09:00:00Z","author":{"login":"octocat"},
     "assets":[{"name":"setup.exe","size":1024,"download_count":0,"url":"https://api.example.test/a/1"}]}
    """;

    private const string UpdatedReply = """
    {"id":77,"tag_name":"v1.3.0","name":"1.3.0 منشور","body":"ملاحظات","draft":false,"prerelease":false,
     "published_at":"2026-12-23T10:00:00Z","created_at":"2026-12-23T09:00:00Z","author":{"login":"octocat"},
     "assets":[]}
    """;

    private const string UploadReply = """
    {"id":9,"name":"GhNvda-1.3.0.zip","size":4096,"download_count":0,
     "url":"https://api.example.test/repos/o/r/releases/assets/9"}
    """;

    [Fact]
    public async Task CreatingAReleasePostsTheFiveFactsTheFormAsksFor()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, CreatedReply);

        var draft = new NewReleaseDraft(" v1.3.0 ", "1.3.0", "ما تغيّر", IsDraft: true, IsPrerelease: true);
        var created = await service.CreateAsync("octocat", "hello-world", draft, CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/releases", request.Uri.ToString());
        Assert.Equal("Bearer gho_stub_token", request.Header("Authorization"));
        Assert.Equal("GhNvda", request.Header("User-Agent"));

        var body = JsonDocument.Parse(request.Body!).RootElement;
        Assert.Equal("v1.3.0", body.GetProperty("tag_name").GetString());
        Assert.Equal("1.3.0", body.GetProperty("name").GetString());
        Assert.Equal("ما تغيّر", body.GetProperty("body").GetString());
        Assert.True(body.GetProperty("draft").GetBoolean());
        Assert.True(body.GetProperty("prerelease").GetBoolean());

        Assert.Equal(77, created.Id);
        Assert.Equal("v1.3.0", created.TagName);
        Assert.True(created.IsDraft);
        Assert.True(created.IsPrerelease);
        Assert.Null(created.PublishedAt);
        Assert.Equal("octocat", created.AuthorLogin);
        Assert.Single(created.Assets);
    }

    [Fact]
    public async Task EditingAReleasePatchesItAndNeverMovesItsTag()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, UpdatedReply);

        var changes = new ReleaseChanges("1.3.0 منشور", "ملاحظات", IsDraft: false, IsPrerelease: false);
        var updated = await service.UpdateAsync("octocat", "hello-world", 77, changes, CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/releases/77", request.Uri.ToString());

        var body = JsonDocument.Parse(request.Body!).RootElement;
        Assert.False(body.TryGetProperty("tag_name", out _));
        Assert.False(body.GetProperty("draft").GetBoolean());
        Assert.Equal("ملاحظات", body.GetProperty("body").GetString());

        Assert.False(updated.IsDraft);
        Assert.NotNull(updated.PublishedAt);
    }

    [Fact]
    public async Task DeletingAReleaseSendsOneDeleteAndReadsNoBody()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);

        await service.DeleteAsync("octocat", "hello-world", 77, CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/releases/77", request.Uri.ToString());
        Assert.Null(request.Body);
    }

    [Fact]
    public async Task AFailedWriteIsAValidationFailureTheScreenCanName()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.UnprocessableEntity, """{"message":"Validation Failed"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.CreateAsync(
            "octocat",
            "hello-world",
            new NewReleaseDraft("v1.3.0", string.Empty, string.Empty, false, false),
            CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
    }

    [Fact]
    public async Task AnUploadGoesToTheUploadsHostWithTheNameAsAQueryParameter()
    {
        var path = Path.Combine(Path.GetTempPath(), "ghnvda-upload-" + Guid.NewGuid().ToString("n") + ".zip");
        await File.WriteAllBytesAsync(path, new byte[2048]);

        try
        {
            var handler = new StubHttpMessageHandler();
            handler.Reply(HttpStatusCode.Created, UploadReply);

            var uploader = new GitHubAssetUploader(
                new StubTokenProvider(),
                new GhNvda.Services.Api.GitHubApiOptions { UploadsBaseUrl = "https://uploads.example.test/" },
                handler);

            var progress = new RecordingProgress<long>();
            var asset = await uploader.UploadAsync(
                new AssetUploadRequest("octocat", "hello-world", 77, path),
                progress,
                CancellationToken.None);

            var request = handler.Requests[0];
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.StartsWith("https://uploads.example.test/repos/octocat/hello-world/releases/77/assets?name=", request.Uri.ToString(), StringComparison.Ordinal);
            Assert.Contains(Uri.EscapeDataString(Path.GetFileName(path)), request.Uri.ToString(), StringComparison.Ordinal);
            Assert.Equal("Bearer gho_stub_token", request.Header("Authorization"));

            Assert.Equal("GhNvda-1.3.0.zip", asset.Name);
            Assert.Equal(4096, asset.SizeInBytes);
            Assert.NotEmpty(progress.Reported);
            Assert.Equal(2048, progress.Reported[^1]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AnUploadOfAFileThatIsNotThereSendsNothing()
    {
        var handler = new StubHttpMessageHandler();

        var uploader = new GitHubAssetUploader(
            new StubTokenProvider(),
            new GhNvda.Services.Api.GitHubApiOptions { UploadsBaseUrl = "https://uploads.example.test/" },
            handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(() => uploader.UploadAsync(
            new AssetUploadRequest("octocat", "hello-world", 77, Path.Combine(Path.GetTempPath(), "ghnvda-not-here-" + Guid.NewGuid().ToString("n") + ".zip")),
            null,
            CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void TheMediaTypeComesFromTheExtension()
    {
        Assert.Equal("application/zip", AssetContentTypes.For("GhNvda-Setup-1.3.0-win-x64.zip"));
        Assert.Equal("application/gzip", AssetContentTypes.For("payload.tar.gz"));
        Assert.Equal("text/markdown", AssetContentTypes.For("notes.md"));
        Assert.Equal("application/octet-stream", AssetContentTypes.For("GhNvda-Setup-1.3.0-win-x64.exe"));
        Assert.Equal("application/octet-stream", AssetContentTypes.For("no-extension"));
    }

    private static (GitHubReleaseWriteService Service, StubHttpMessageHandler Handler) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();

        var client = new GhNvda.Services.Api.GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GhNvda.Services.Api.GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            new RecordingDelay(clock).Delay,
            clock.Read);

        return (new GitHubReleaseWriteService(client), handler);
    }
}
