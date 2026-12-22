using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The API client's contract with the rest of the app: every failure arrives classified, every request
/// carries the three headers GitHub requires plus the token, reads are conditional, and only what is
/// safe to repeat is repeated.
/// </summary>
public class ApiClientTests
{
    private const string UserReply = """{"login":"octocat","id":583231}""";

    [Fact]
    public async Task EveryRequest_CarriesTheHeadersGitHubRequires()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply);

        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        var request = Assert.Single(handler.Requests);

        Assert.Equal("Bearer gho_stub_token", request.Header("Authorization"));
        Assert.Equal("application/vnd.github+json", request.Header("Accept"));
        Assert.Equal("2026-03-10", request.Header("X-GitHub-Api-Version"));
        Assert.Equal("GhNvda", request.Header("User-Agent"));
        Assert.Equal("https://api.example.test/user", request.Uri.ToString());
    }

    [Fact]
    public async Task Get_AddsTheQueryStringAndSkipsNulls()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply);

        await client.GetAsync<JsonElement>(
            "/user",
            new Dictionary<string, string?> { ["page"] = "2", ["sort"] = "updated", ["label"] = null },
            CancellationToken.None);

        Assert.Equal("https://api.example.test/user?page=2&sort=updated", handler.Requests[0].Uri.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, GitHubErrorKind.Auth)]
    [InlineData(HttpStatusCode.NotFound, GitHubErrorKind.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity, GitHubErrorKind.Validation)]
    public async Task StatusCodes_BecomeTheMatchingKind(HttpStatusCode status, GitHubErrorKind expected)
    {
        var (client, handler, _, _) = Create();

        handler.Reply(status, """{"message":"nope"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(expected, failure.Error.Kind);
        Assert.Equal((int)status, failure.Error.StatusCode);
        Assert.Equal("nope", failure.Error.Detail);
    }

    [Fact]
    public async Task ForbiddenWithoutRateLimitEvidence_IsAPermissionProblem()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.Forbidden,
            """{"message":"Resource not accessible by personal access token"}""",
            ("x-ratelimit-remaining", "4999"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Permission, failure.Error.Kind);
    }

    [Fact]
    public async Task ForbiddenWithNoBudgetLeft_IsARateLimit()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.Forbidden,
            """{"message":"API rate limit exceeded"}""",
            ("x-ratelimit-remaining", "0"),
            ("x-ratelimit-limit", "5000"),
            ("x-ratelimit-reset", ResetInSeconds(45).ToString()));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.RateLimit, failure.Error.Kind);
    }

    [Fact]
    public async Task ATokenThatIsGone_IsAnAuthFailureTheScreenCanExplain()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);
    }

    [Fact]
    public async Task ATransportFailure_IsANetworkErrorAfterTheRetriesRunOut()
    {
        var (client, handler, delay, _) = Create();

        handler.FailWith(new HttpRequestException("connection refused"))
            .FailWith(new HttpRequestException("connection refused"))
            .FailWith(new HttpRequestException("connection refused"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Network, failure.Error.Kind);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2) }, delay.Waits.ToArray());
    }

    [Fact]
    public async Task ACancelledCall_IsACancelledFailure()
    {
        var (client, handler, _, _) = Create();

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        handler.Reply(HttpStatusCode.OK, UserReply);

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, cancellation.Token));

        Assert.Equal(GitHubErrorKind.Canceled, failure.Error.Kind);
    }

    [Fact]
    public async Task TheRateLimitSnapshot_ComesFromTheHeaders()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.OK,
            UserReply,
            ("x-ratelimit-limit", "5000"),
            ("x-ratelimit-remaining", "4987"),
            ("x-ratelimit-reset", ResetInSeconds(600).ToString()),
            ("x-ratelimit-resource", "core"));

        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        var snapshot = client.RateLimit;

        Assert.Equal(5000, snapshot.Limit);
        Assert.Equal(4987, snapshot.Remaining);
        Assert.Equal("core", snapshot.Resource);
        Assert.NotNull(snapshot.ResetAt);
        Assert.False(snapshot.IsUnknown);
    }

    [Fact]
    public async Task GraphQlErrors_AreClassifiedEvenThoughTheStatusIsTwoHundred()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.OK,
            """{"data":null,"errors":[{"type":"NOT_FOUND","message":"Could not resolve to a Repository with the name 'o/n'."}]}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            client.QueryAsync<JsonElement>("query { viewer { login } }", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.NotFound, failure.Error.Kind);
        Assert.Contains("Could not resolve", failure.Error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GraphQlRateLimit_IsARateLimitAndNotAnUnknownError()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.OK,
            """{"data":null,"errors":[{"type":"RATE_LIMITED","message":"API rate limit exceeded for user ID 1."}]}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            client.QueryAsync<JsonElement>("query { viewer { login } }", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.RateLimit, failure.Error.Kind);
    }

    [Fact]
    public async Task GraphQlPartialDataBesideAnError_IsStillAFailure()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.OK,
            """{"data":{"viewer":{"login":"octocat"}},"errors":[{"message":"Something went wrong"}]}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            client.QueryAsync<JsonElement>("query { viewer { login } }", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
        Assert.Contains("Something went wrong", failure.Error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGraphQlQuery_IsRetriedButAMutationIsNot()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.BadGateway, """{"message":"bad gateway"}""")
            .Reply(HttpStatusCode.OK, """{"data":{"viewer":{"login":"octocat"}}}""");

        var query = await client.QueryAsync<JsonElement>("query { viewer { login } }", null, CancellationToken.None);

        Assert.Equal("octocat", query.GetProperty("viewer").GetProperty("login").GetString());
        Assert.Equal(2, handler.Requests.Count);

        handler.Reply(HttpStatusCode.BadGateway, """{"message":"bad gateway"}""")
            .Reply(HttpStatusCode.OK, """{"data":{"addStar":{"clientMutationId":null}}}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            client.QueryAsync<JsonElement>("mutation { addStar(input: {}) { clientMutationId } }", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);

        // Two requests for the query (one retry) and exactly one for the mutation.
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task AServerError_IsRetriedTwiceThenReported()
    {
        var (client, handler, delay, _) = Create();

        handler.Reply(HttpStatusCode.InternalServerError, """{"message":"boom"}""")
            .Reply(HttpStatusCode.ServiceUnavailable, """{"message":"later"}""")
            .Reply(HttpStatusCode.InternalServerError, """{"message":"boom"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, delay.Waits.Count);
    }

    [Fact]
    public async Task ARetryAfterHeader_IsHonouredBeforeRepeatingARead()
    {
        var (client, handler, delay, _) = Create();

        handler.Reply(HttpStatusCode.TooManyRequests, """{"message":"slow down"}""", ("retry-after", "2"))
            .Reply(HttpStatusCode.OK, UserReply);

        var user = await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        Assert.Equal("octocat", user.GetProperty("login").GetString());
        Assert.Equal(new[] { TimeSpan.FromSeconds(2) }, delay.Waits.ToArray());
    }

    [Fact]
    public async Task ARateLimitThatClearsTooLate_IsReportedInsteadOfWaiting()
    {
        var (client, handler, delay, _) = Create();

        handler.Reply(
            HttpStatusCode.TooManyRequests,
            """{"message":"slow down"}""",
            ("retry-after", "600"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.RateLimit, failure.Error.Kind);
        Assert.Single(handler.Requests);
        Assert.Empty(delay.Waits);
    }

    [Fact]
    public async Task AWrite_IsNeverRetried()
    {
        var (client, handler, delay, _) = Create();

        handler.Reply(HttpStatusCode.BadGateway, """{"message":"bad gateway"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            client.SendAsync<JsonElement>(HttpMethod.Post, "repos/octocat/hello/issues", new { title = "x" }, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Unknown, failure.Error.Kind);
        Assert.Single(handler.Requests);
        Assert.Empty(delay.Waits);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    }

    [Fact]
    public async Task AConditionalRead_SendsIfNoneMatchAndAnswersFromTheCacheOn304()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply, ("ETag", "\"abc123\""))
            .Reply(HttpStatusCode.NotModified);

        var first = await client.GetAsync<JsonElement>("user", null, CancellationToken.None);
        var second = await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        Assert.Equal("octocat", first.GetProperty("login").GetString());
        Assert.Equal("octocat", second.GetProperty("login").GetString());
        Assert.Null(handler.Requests[0].Header("If-None-Match"));
        Assert.Contains("abc123", handler.Requests[1].Header("If-None-Match"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWrite_ClearsTheCacheSoTheNextReadIsNotStale()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply, ("ETag", "\"abc123\""))
            .Reply(HttpStatusCode.OK, """{"number":7}""")
            .Reply(HttpStatusCode.OK, """{"login":"octocat"}""", ("ETag", "\"def456\""));

        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);
        await client.SendAsync<JsonElement>(HttpMethod.Post, "repos/o/r/issues", new { title = "x" }, CancellationToken.None);
        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        Assert.Null(handler.Requests[2].Header("If-None-Match"));
    }

    private static long ResetInSeconds(int seconds) =>
        DateTimeOffset.UtcNow.AddSeconds(seconds).ToUnixTimeSeconds();

    private static (GitHubApiClient Client, StubHttpMessageHandler Handler, RecordingDelay Delay, FakeLogger Logger) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();
        var delay = new RecordingDelay(clock);

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            delay.Delay,
            clock.Read);

        return (client, handler, delay, logger);
    }
}
