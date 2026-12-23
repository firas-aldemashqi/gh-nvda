using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Releases;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The release service: GitHub's ReleaseConnection, Release, ReleaseAsset and Ref connections, mapped to
/// the rows and the detail the release screens read. The query document and its variables are asserted
/// from the request body, so a change to a field name or to an ordering fails here rather than in front
/// of a screen reader on the machine that ships the app.
/// </summary>
public class ReleaseServiceTests
{
    private const string ReleasesReply = """
    {"data":{"repository":{"releases":{"totalCount":2,"pageInfo":{"hasNextPage":true,"endCursor":"rc-2"},"nodes":[
      {"tagName":"v1.2.0","name":"1.2.0","isDraft":false,"isPrerelease":false,"isLatest":true,
       "publishedAt":"2026-12-20T09:15:00Z","createdAt":"2026-12-19T09:15:00Z","author":{"login":"octocat"},
       "description":"Notes for 1.2.0",
       "releaseAssets":{"totalCount":2,"nodes":[
         {"name":"GhNvda-Setup-1.2.0-win-x64.exe","size":105906176,"downloadCount":12,"url":"https://api.github.com/repos/o/r/releases/assets/1"},
         {"name":"GhNvda-1.2.0-win-x64.zip","size":4096,"downloadCount":3,"url":"https://api.github.com/repos/o/r/releases/assets/2"}
       ]}},
      {"tagName":"v1.1.0-beta","name":null,"isDraft":false,"isPrerelease":true,"isLatest":false,
       "publishedAt":"2026-11-02T09:15:00Z","createdAt":"2026-11-01T09:15:00Z","author":null,
       "description":null,
       "releaseAssets":{"totalCount":0,"nodes":[]}}
    ]}}}}
    """;

    private const string TagsReply = """
    {"data":{"repository":{"refs":{"totalCount":2,"pageInfo":{"hasNextPage":false,"endCursor":"tc-2"},"nodes":[
      {"name":"v1.2.0","target":{"oid":"abc123","committedDate":"2026-12-19T09:15:00Z"}},
      {"name":"v0.9.0","target":{"oid":"def456"}}
    ]}}}}
    """;

    private const string OneReleaseReply = """
    {"data":{"repository":{"release":{"tagName":"v1.2.0","name":"1.2.0","isDraft":false,"isPrerelease":false,
      "isLatest":true,"publishedAt":"2026-12-20T09:15:00Z","createdAt":"2026-12-19T09:15:00Z",
      "author":{"login":"octocat"},"description":"Notes for 1.2.0",
      "releaseAssets":{"totalCount":1,"nodes":[
        {"name":"setup.exe","size":1024,"downloadCount":7,"url":"https://api.github.com/a/1"}
      ]}}}}}
    """;

    [Fact]
    public async Task Releases_AreMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, ReleasesReply);

        var page = await service.GetReleasesAsync("octocat", "hello-world", Paged(), CancellationToken.None);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal("rc-2", page.NextCursor);
        Assert.Equal(2, page.Items.Count);

        var latest = page.Items[0];
        Assert.Equal("v1.2.0", latest.TagName);
        Assert.Equal("1.2.0", latest.Name);
        Assert.False(latest.IsDraft);
        Assert.False(latest.IsPrerelease);
        Assert.True(latest.IsLatest);
        Assert.Equal("octocat", latest.AuthorLogin);
        Assert.Equal("Notes for 1.2.0", latest.Description);
        Assert.Equal(2, latest.AssetTotalCount);

        var setup = latest.Assets[0];
        Assert.Equal("GhNvda-Setup-1.2.0-win-x64.exe", setup.Name);
        Assert.Equal(105906176, setup.SizeInBytes);
        Assert.Equal(12, setup.DownloadCount);
        Assert.Equal("https://api.github.com/repos/o/r/releases/assets/1", setup.ApiUrl);

        var beta = page.Items[1];
        Assert.True(beta.IsPrerelease);
        Assert.False(beta.IsLatest);
        Assert.Equal(string.Empty, beta.AuthorLogin);
        Assert.Empty(beta.Assets);
        Assert.Equal("v1.1.0-beta", beta.DisplayName);
    }

    [Fact]
    public async Task TheReleaseQueryAsksForTheFieldsTheScreenShows()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, ReleasesReply);

        await service.GetReleasesAsync("octocat", "hello-world", Paged(), CancellationToken.None);

        var body = System.Text.Json.JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        foreach (var field in new[] { "tagName", "isLatest", "isDraft", "isPrerelease", "publishedAt", "downloadCount", "totalCount" })
        {
            Assert.Contains(field, query, StringComparison.Ordinal);
        }

        Assert.Contains("orderBy: { field: CREATED_AT, direction: DESC }", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tags_AreMappedWithTheirCommitDate()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, TagsReply);

        var page = await service.GetTagsAsync("octocat", "hello-world", Paged(), CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Null(page.NextCursor);

        Assert.Equal("v1.2.0", page.Items[0].Name);
        Assert.Equal("abc123", page.Items[0].CommitSha);
        Assert.NotNull(page.Items[0].CommittedAt);

        // A tag that points at something other than a commit carries no date, and the screen says the
        // date is unknown instead of inventing one.
        Assert.Equal("v0.9.0", page.Items[1].Name);
        Assert.Null(page.Items[1].CommittedAt);
    }

    [Fact]
    public async Task TheTagQueryAsksForTheTagPrefixAndOrdersByCommitDate()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, TagsReply);

        await service.GetTagsAsync("octocat", "hello-world", Paged(), CancellationToken.None);

        var body = System.Text.Json.JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        Assert.Contains("refPrefix: \"refs/tags/\"", query, StringComparison.Ordinal);
        Assert.Contains("orderBy: { field: TAG_COMMIT_DATE, direction: DESC }", query, StringComparison.Ordinal);
        Assert.Contains("committedDate", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneRelease_IsReadByItsTag()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, OneReleaseReply);

        var release = await service.GetReleaseAsync("octocat", "hello-world", "v1.2.0", CancellationToken.None);

        Assert.NotNull(release);
        Assert.Equal("v1.2.0", release!.TagName);
        Assert.True(release.IsLatest);
        Assert.Single(release.Assets);
        Assert.Equal(7, release.Assets[0].DownloadCount);

        var body = System.Text.Json.JsonDocument.Parse(handler.Requests[0].Body!);
        var variables = body.RootElement.GetProperty("variables");

        Assert.Equal("v1.2.0", variables.GetProperty("tag").GetString());
        Assert.Contains("release(tagName: $tag)", body.RootElement.GetProperty("query").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATagWithNoRelease_AnswersNull()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, """{"data":{"repository":{"release":null}}}""");

        var release = await service.GetReleaseAsync("octocat", "hello-world", "v0.1.0", CancellationToken.None);

        Assert.Null(release);
    }

    [Fact]
    public async Task ARepositoryWithNoReleases_IsAnEmptyPageAndNotAFailure()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, """{"data":{"repository":{"releases":{"totalCount":0,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[]}}}}""");

        var page = await service.GetReleasesAsync("octocat", "hello-world", Paged(), CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Null(page.NextCursor);
        Assert.Equal(0, page.TotalCount);
    }

    [Fact]
    public async Task ARepositoryTheAccountCannotSee_FailsAsNotFound()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, """{"data":{"repository":null}}""");

        var page = await service.GetReleasesAsync("octocat", "secret", Paged(), CancellationToken.None);

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task TheCursorOfTheLastPageIsSentAsTheAfterVariable()
    {
        var (service, handler) = Create();
        handler.Reply(System.Net.HttpStatusCode.OK, ReleasesReply);

        await service.GetReleasesAsync(
            "octocat",
            "hello-world",
            new PagedRequest(50, "rc-9"),
            CancellationToken.None);

        var body = System.Text.Json.JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("rc-9", body.RootElement.GetProperty("variables").GetProperty("after").GetString());
    }

    private static PagedRequest Paged() => new(50, null);

    private static (GitHubReleaseService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubReleaseService(client), handler);
    }
}
