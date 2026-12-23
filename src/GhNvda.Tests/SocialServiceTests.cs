using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Social;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The social surface: what GitHub's answers turn into, what the app asks for, and the one rule the
/// toggles live by, that the state a write returns is the state the server reported rather than the
/// state the app asked for.
/// </summary>
public class SocialServiceTests
{
    private const string EngagementReply = """
    {"data":{"viewer":{"login":"octocat"},"repository":{"name":"hello-world","owner":{"__typename":"User","login":"octocat"},"viewerHasStarred":true,"stargazerCount":81,"viewerSubscription":"SUBSCRIBED"}}}
    """;

    private const string OrganizationReply = """
    {"data":{"viewer":{"login":"octocat"},"repository":{"name":"hello-world","owner":{"__typename":"Organization","login":"octo-org"},"viewerHasStarred":false,"stargazerCount":4,"viewerSubscription":null}}}
    """;

    private const string UserReply = """
    {"data":{"user":{"login":"hubot","viewerIsFollowing":false,"followers":{"totalCount":42},"following":{"totalCount":7}}}}
    """;

    [Fact]
    public async Task TheEngagement_IsMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, EngagementReply);

        var engagement = await service.GetRepositoryEngagementAsync("octocat", "hello-world", CancellationToken.None);

        Assert.NotNull(engagement);
        Assert.Equal("octocat/hello-world", engagement!.FullName);
        Assert.Equal("octocat", engagement.ViewerLogin);
        Assert.True(engagement.Starred);
        Assert.Equal(81, engagement.StarCount);
        Assert.Equal(WatchReason.AllActivity, engagement.Watch);
        Assert.Equal(AccountKind.User, engagement.OwnerKind);
        Assert.True(engagement.IsOwnRepository);
        Assert.False(engagement.CanFollow);
    }

    [Fact]
    public async Task TheEngagementQuery_AsksForTheDocumentedFields()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, EngagementReply);

        await service.GetRepositoryEngagementAsync("octocat", "hello-world", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        using var body = JsonDocument.Parse(request.Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        Assert.Contains("repository(owner: $owner, name: $name)", query, StringComparison.Ordinal);
        Assert.Contains("viewerHasStarred", query, StringComparison.Ordinal);
        Assert.Contains("stargazerCount", query, StringComparison.Ordinal);
        Assert.Contains("viewerSubscription", query, StringComparison.Ordinal);
        Assert.Contains("__typename", query, StringComparison.Ordinal);
        Assert.Contains("viewer { login }", query, StringComparison.Ordinal);

        var variables = body.RootElement.GetProperty("variables");
        Assert.Equal("octocat", variables.GetProperty("owner").GetString());
        Assert.Equal("hello-world", variables.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ARepositoryTheAccountCannotSee_IsNullNotAnError()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"viewer":{"login":"octocat"},"repository":null}}""");

        var engagement = await service.GetRepositoryEngagementAsync("octocat", "missing", CancellationToken.None);

        Assert.Null(engagement);
    }

    [Theory]
    [InlineData("SUBSCRIBED", WatchReason.AllActivity)]
    [InlineData("IGNORED", WatchReason.Ignore)]
    [InlineData("UNSUBSCRIBED", WatchReason.Participating)]
    [InlineData(null, WatchReason.Participating)]
    [InlineData("SOMETHING_NEW", WatchReason.Unknown)]
    public async Task EverySubscriptionStateBecomesOneReason(string? state, WatchReason expected)
    {
        var (service, handler) = Create();
        var subscription = state is null ? "null" : "\"" + state + "\"";
        var reply = "{\"data\":{\"viewer\":{\"login\":\"octocat\"},\"repository\":{\"name\":\"hello-world\","
            + "\"owner\":{\"__typename\":\"User\",\"login\":\"octocat\"},\"viewerHasStarred\":false,"
            + "\"stargazerCount\":1,\"viewerSubscription\":" + subscription + "}}}";

        handler.Reply(HttpStatusCode.OK, reply);

        var engagement = await service.GetRepositoryEngagementAsync("octocat", "hello-world", CancellationToken.None);

        Assert.Equal(expected, engagement!.Watch);
    }

    [Fact]
    public async Task AnOrganizationOwner_CannotBeFollowed()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, OrganizationReply);

        var engagement = await service.GetRepositoryEngagementAsync("octo-org", "hello-world", CancellationToken.None);

        Assert.Equal(AccountKind.Organization, engagement!.OwnerKind);
        Assert.False(engagement.CanFollow);
        Assert.Equal(WatchReason.Participating, engagement.Watch);
    }

    [Fact]
    public async Task Starring_PutsWithNoBody_ThenAnnouncesTheStateGitHubReports()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.OK, EngagementReply);

        var current = Engagement(starred: false, stars: 80, watch: WatchReason.Participating);
        var state = await service.SetStarAsync("octocat", "hello-world", starred: true, current, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);

        var write = handler.Requests[0];
        Assert.Equal(HttpMethod.Put, write.Method);
        Assert.Equal("https://api.example.test/user/starred/octocat/hello-world", write.Uri.ToString());
        Assert.Null(write.Body);

        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);

        // The read-back said 81, so that is what the screen will announce.
        Assert.True(state.Starred);
        Assert.Equal(81, state.StarCount);
    }

    [Fact]
    public async Task Unstarring_Deletes()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"viewer":{"login":"octocat"},"repository":{"name":"hello-world","owner":{"__typename":"User","login":"octocat"},"viewerHasStarred":false,"stargazerCount":80,"viewerSubscription":null}}}
        """);

        var current = Engagement(starred: true, stars: 81, watch: WatchReason.Participating);
        var state = await service.SetStarAsync("octocat", "hello-world", starred: false, current, CancellationToken.None);

        Assert.Equal(HttpMethod.Delete, handler.Requests[0].Method);
        Assert.False(state.Starred);
        Assert.Equal(80, state.StarCount);
    }

    [Fact]
    public async Task AStarWhoseReadBackFails_StillReportsTheStateTheWriteConfirmed()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.NotFound, """{"message":"Not Found"}""");

        var current = Engagement(starred: false, stars: 80, watch: WatchReason.Participating);
        var state = await service.SetStarAsync("octocat", "hello-world", starred: true, current, CancellationToken.None);

        Assert.True(state.Starred);
        Assert.Equal(81, state.StarCount);
    }

    [Fact]
    public async Task AStarGitHubRefuses_ThrowsAndWritesNothing()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Forbidden, """{"message":"You do not have permission"}""");

        var current = Engagement(starred: false, stars: 80, watch: WatchReason.Participating);
        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => service.SetStarAsync("octocat", "hello-world", starred: true, current, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Permission, failure.Error.Kind);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task WatchingEverything_SetsBothFlagsOnTheSubscription()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"subscribed":true,"ignored":false}""");
        handler.Reply(HttpStatusCode.OK, EngagementReply);

        var current = Engagement(starred: true, stars: 81, watch: WatchReason.Participating);
        var state = await service.SetWatchAsync("octocat", "hello-world", WatchReason.AllActivity, current, CancellationToken.None);

        var write = handler.Requests[0];
        Assert.Equal(HttpMethod.Put, write.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/subscription", write.Uri.ToString());

        using var body = JsonDocument.Parse(write.Body!);
        Assert.True(body.RootElement.GetProperty("subscribed").GetBoolean());
        Assert.False(body.RootElement.GetProperty("ignored").GetBoolean());

        Assert.Equal(WatchReason.AllActivity, state.Watch);
    }

    [Fact]
    public async Task IgnoringARepository_SetsIgnoredAndClearsSubscribed()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"subscribed":false,"ignored":true}""");
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"viewer":{"login":"octocat"},"repository":{"name":"hello-world","owner":{"__typename":"User","login":"octocat"},"viewerHasStarred":true,"stargazerCount":81,"viewerSubscription":"IGNORED"}}}
        """);

        var current = Engagement(starred: true, stars: 81, watch: WatchReason.Participating);
        var state = await service.SetWatchAsync("octocat", "hello-world", WatchReason.Ignore, current, CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.False(body.RootElement.GetProperty("subscribed").GetBoolean());
        Assert.True(body.RootElement.GetProperty("ignored").GetBoolean());

        Assert.Equal(WatchReason.Ignore, state.Watch);
    }

    [Fact]
    public async Task StoppingTheWatch_DeletesTheSubscription()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.OK, OrganizationReply);

        var current = Engagement(starred: false, stars: 4, watch: WatchReason.AllActivity);
        var state = await service.SetWatchAsync("octo-org", "hello-world", WatchReason.Participating, current, CancellationToken.None);

        Assert.Equal(HttpMethod.Delete, handler.Requests[0].Method);
        Assert.Equal("https://api.example.test/repos/octo-org/hello-world/subscription", handler.Requests[0].Uri.ToString());
        Assert.Equal(WatchReason.Participating, state.Watch);
    }

    [Fact]
    public async Task AnUnknownWatchReason_IsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var current = Engagement(starred: false, stars: 0, watch: WatchReason.Participating);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.SetWatchAsync("octocat", "hello-world", WatchReason.Unknown, current, CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task TheUserEngagement_CarriesTheFollowRelationAndBothCounts()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, UserReply);

        var engagement = await service.GetUserEngagementAsync("hubot", CancellationToken.None);

        Assert.NotNull(engagement);
        Assert.Equal("hubot", engagement!.Login);
        Assert.False(engagement.Following);
        Assert.Equal(42, engagement.Followers);
        Assert.Equal(7, engagement.FollowingCount);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;
        Assert.Contains("user(login: $login)", query, StringComparison.Ordinal);
        Assert.Contains("viewerIsFollowing", query, StringComparison.Ordinal);
        Assert.Contains("followers { totalCount }", query, StringComparison.Ordinal);
        Assert.Contains("following { totalCount }", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOrganizationLogin_HasNoFollowRelation()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"user":null}}""");

        Assert.Null(await service.GetUserEngagementAsync("octo-org", CancellationToken.None));
    }

    [Fact]
    public async Task Following_PutsThenAnnouncesTheStateGitHubReports()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"user":{"login":"hubot","viewerIsFollowing":true,"followers":{"totalCount":43},"following":{"totalCount":7}}}}
        """);

        var current = new UserEngagement("hubot", false, 42, 7);
        var state = await service.SetFollowAsync("hubot", following: true, current, CancellationToken.None);

        var write = handler.Requests[0];
        Assert.Equal(HttpMethod.Put, write.Method);
        Assert.Equal("https://api.example.test/user/following/hubot", write.Uri.ToString());
        Assert.Null(write.Body);

        Assert.True(state.Following);
        Assert.Equal(43, state.Followers);
    }

    [Fact]
    public async Task Unfollowing_Deletes()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"user":{"login":"hubot","viewerIsFollowing":false,"followers":{"totalCount":42},"following":{"totalCount":7}}}}
        """);

        var current = new UserEngagement("hubot", true, 43, 7);
        var state = await service.SetFollowAsync("hubot", following: false, current, CancellationToken.None);

        Assert.Equal(HttpMethod.Delete, handler.Requests[0].Method);
        Assert.False(state.Following);
        Assert.Equal(42, state.Followers);
    }

    [Fact]
    public async Task AFollowWhoseReadBackFails_StillReportsTheStateTheWriteConfirmed()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);
        handler.Reply(HttpStatusCode.NotFound, """{"message":"Not Found"}""");

        var current = new UserEngagement("hubot", false, 42, 7);
        var state = await service.SetFollowAsync("hubot", following: true, current, CancellationToken.None);

        Assert.True(state.Following);
        Assert.Equal(43, state.Followers);
    }

    [Fact]
    public async Task TheStarredList_IsMappedWithTheStarDate()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"viewer":{"starredRepositories":{"totalCount":2,"isOverLimit":false,"pageInfo":{"hasNextPage":true,"endCursor":"cursor-1"},"edges":[
          {"starredAt":"2026-12-21T10:00:00Z","node":{"databaseId":1296269,"name":"Hello-World","owner":{"login":"octocat"},"description":"first","isPrivate":false,"stargazerCount":80}},
          {"starredAt":"2026-12-20T09:00:00Z","node":{"databaseId":2,"name":"empty","owner":{"login":"octocat"},"description":null,"isPrivate":true,"stargazerCount":0}}
        ]}}}}
        """);

        var page = await service.GetStarredRepositoriesAsync(PagedRequest.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal("cursor-1", page.NextCursor);
        Assert.False(page.TruncatedByGitHub);

        var first = page.Items[0];
        Assert.Equal(1296269, first.Id);
        Assert.Equal("octocat/Hello-World", first.FullName);
        Assert.Equal(80, first.StarCount);
        Assert.Equal(DateTimeOffset.Parse("2026-12-21T10:00:00Z"), first.StarredAt);

        Assert.True(page.Items[1].IsPrivate);
        Assert.Null(page.Items[1].Description);
    }

    [Fact]
    public async Task TheStarredList_AsksForTheDocumentedOrderAndReportsGitHubsTruncation()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"viewer":{"starredRepositories":{"totalCount":5000,"isOverLimit":true,"pageInfo":{"hasNextPage":false,"endCursor":null},"edges":[]}}}}
        """);

        var page = await service.GetStarredRepositoriesAsync(new PagedRequest(500, null), CancellationToken.None);

        Assert.True(page.TruncatedByGitHub);
        Assert.Equal(5000, page.TotalCount);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;
        Assert.Contains("starredRepositories(", query, StringComparison.Ordinal);
        Assert.Contains("orderBy: { field: STARRED_AT, direction: DESC }", query, StringComparison.Ordinal);
        Assert.Contains("isOverLimit", query, StringComparison.Ordinal);
        Assert.Contains("starredAt", query, StringComparison.Ordinal);

        // GitHub serves at most 100 nodes per page and refuses a first value below 1.
        Assert.Equal(100, body.RootElement.GetProperty("variables").GetProperty("first").GetInt32());
    }

    private static RepositoryEngagement Engagement(bool starred, int stars, WatchReason watch) =>
        new("octocat", "hello-world", "octocat", starred, stars, watch, AccountKind.User, "octocat");

    private static (GitHubSocialService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubSocialService(client), handler);
    }
}
