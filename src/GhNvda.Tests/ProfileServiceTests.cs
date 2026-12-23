using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Profiles;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The profile service: what GitHub's GraphQL answers turn into, and what the app asks for. The replies
/// below are shaped like GitHub's own schema for these fields, and the queries are checked for the
/// arguments that make the difference between "the repositories this account owns" and "everything it
/// can see", and between the two repository connections a profile shows.
/// </summary>
public class ProfileServiceTests
{
    private const string ProfileReply = """
    {"data":{"viewer":{"login":"octocat","name":"The Octocat","bio":"Building things.","url":"https://github.com/octocat","repositories":{"totalCount":8},"followers":{"totalCount":1345},"following":{"totalCount":9},"starredRepositories":{"totalCount":42}}}}
    """;

    private const string OwnedReply = """
    {"data":{"user":{"repositories":{"totalCount":2,"pageInfo":{"hasNextPage":true,"endCursor":"cursor-1"},"nodes":[
      {"databaseId":1296269,"name":"Hello-World","owner":{"login":"octocat"},"description":"This your first repo","isPrivate":false,"defaultBranchRef":{"name":"main"},"primaryLanguage":{"name":"C#"},"stargazerCount":80,"updatedAt":"2026-12-20T10:30:00Z"},
      {"databaseId":2,"name":"empty-repo","owner":{"login":"octocat"},"description":null,"isPrivate":true,"defaultBranchRef":null,"primaryLanguage":null,"stargazerCount":0,"updatedAt":"2026-12-19T08:00:00Z"}
    ]}}}}
    """;

    private const string StarredReply = """
    {"data":{"user":{"starredRepositories":{"totalCount":1,"pageInfo":{"hasNextPage":false,"endCursor":"cursor-2"},"edges":[
      {"node":{"databaseId":77,"name":"linux","owner":{"login":"torvalds"},"description":"Linux kernel source tree","isPrivate":false,"defaultBranchRef":{"name":"master"},"primaryLanguage":{"name":"C"},"stargazerCount":180000,"updatedAt":"2026-12-18T06:00:00Z"}}
    ]}}}}
    """;

    [Fact]
    public async Task TheSignedInAccountsProfile_IsMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ProfileReply);

        var profile = await service.GetProfileAsync(null, CancellationToken.None);

        Assert.NotNull(profile);
        Assert.Equal("octocat", profile!.Login);
        Assert.Equal("The Octocat", profile.Name);
        Assert.Equal("Building things.", profile.Bio);
        Assert.Equal("https://github.com/octocat", profile.Url);
        Assert.Equal(8, profile.RepositoryCount);
        Assert.Equal(1345, profile.FollowerCount);
        Assert.Equal(9, profile.FollowingCount);
        Assert.Equal(42, profile.StarredCount);
        Assert.True(profile.IsViewer);
    }

    [Fact]
    public async Task TheProfileQueryAsksForTheFourCountsAndTheThreeTextFields()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ProfileReply);

        await service.GetProfileAsync(null, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);

        using var body = JsonDocument.Parse(request.Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        Assert.Contains("viewer", query, StringComparison.Ordinal);
        Assert.Contains("name", query, StringComparison.Ordinal);
        Assert.Contains("bio", query, StringComparison.Ordinal);
        Assert.Contains("repositories(ownerAffiliations: [OWNER]) { totalCount }", query, StringComparison.Ordinal);
        Assert.Contains("followers { totalCount }", query, StringComparison.Ordinal);
        Assert.Contains("following { totalCount }", query, StringComparison.Ordinal);
        Assert.Contains("starredRepositories { totalCount }", query, StringComparison.Ordinal);

        // The viewer query takes no variables at all, so nothing about the account travels in the body.
        Assert.False(body.RootElement.TryGetProperty("variables", out _));
    }

    [Fact]
    public async Task AnotherAccountIsReadByItsLogin()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"user":{"login":"hubot","name":null,"bio":null,"url":"https://github.com/hubot","repositories":{"totalCount":0},"followers":{"totalCount":0},"following":{"totalCount":0},"starredRepositories":{"totalCount":0}}}}
        """);

        var profile = await service.GetProfileAsync("hubot", CancellationToken.None);

        Assert.NotNull(profile);
        Assert.Equal("hubot", profile!.Login);
        Assert.Null(profile.Name);
        Assert.Null(profile.Bio);
        Assert.False(profile.IsViewer);
        Assert.Equal("hubot", profile.DisplayLabel);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Contains("user(login: $login)", body.RootElement.GetProperty("query").GetString()!, StringComparison.Ordinal);
        Assert.Equal("hubot", body.RootElement.GetProperty("variables").GetProperty("login").GetString());
    }

    [Fact]
    public async Task AnAccountThatDoesNotExist_IsNullNotAnError()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"user":null}}""");

        Assert.Null(await service.GetProfileAsync("nobody-here", CancellationToken.None));
    }

    [Fact]
    public async Task OwnedRepositoriesAreFilteredToTheAccountThatOwnsThem()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, OwnedReply);

        var page = await service.GetOwnedRepositoriesAsync("octocat", PagedRequest.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal("cursor-1", page.NextCursor);
        Assert.Equal("octocat/Hello-World", page.Items[0].FullName);
        Assert.True(page.Items[1].IsPrivate);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        Assert.Contains("ownerAffiliations: [OWNER]", query, StringComparison.Ordinal);
        Assert.Contains("nodes {", query, StringComparison.Ordinal);
        Assert.Contains("orderBy: { field: UPDATED_AT, direction: DESC }", query, StringComparison.Ordinal);

        var variables = body.RootElement.GetProperty("variables");
        Assert.Equal("octocat", variables.GetProperty("login").GetString());
    }

    [Fact]
    public async Task StarredRepositoriesAreReadThroughTheEdges()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, StarredReply);

        var page = await service.GetStarredRepositoriesAsync("octocat", PagedRequest.First, CancellationToken.None);

        Assert.Single(page.Items);
        Assert.Equal("torvalds/linux", page.Items[0].FullName);
        Assert.Equal(180000, page.Items[0].StarCount);
        Assert.Null(page.NextCursor);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        // The star's own time lives on the edge, so the row is the edge's node.
        Assert.Contains("starredRepositories(", query, StringComparison.Ordinal);
        Assert.Contains("edges {", query, StringComparison.Ordinal);
        Assert.Contains("node {", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePageSizeIsClampedToWhatGitHubServes()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, OwnedReply);

        await service.GetOwnedRepositoriesAsync("octocat", new PagedRequest(500, "cursor-1"), CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var variables = body.RootElement.GetProperty("variables");

        Assert.Equal(100, variables.GetProperty("first").GetInt32());
        Assert.Equal("cursor-1", variables.GetProperty("after").GetString());
    }

    [Fact]
    public void ARepositoryListNeedsALogin()
    {
        var (service, _) = Create();

        Assert.Throws<ArgumentException>(() =>
        {
            _ = service.GetOwnedRepositoriesAsync(" ", PagedRequest.First, CancellationToken.None);
        });

        Assert.Throws<ArgumentException>(() =>
        {
            _ = service.GetStarredRepositoriesAsync(string.Empty, PagedRequest.First, CancellationToken.None);
        });
    }

    private static (GitHubProfileService Service, StubHttpMessageHandler Handler) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            new RecordingDelay(clock).Delay,
            clock.Read);

        return (new GitHubProfileService(client), handler);
    }
}
