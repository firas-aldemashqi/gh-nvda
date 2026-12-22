using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Issues;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The issue service: GitHub's IssueConnection and Issue, mapped to the rows and the detail the issue
/// screens read. The query shapes are asserted from the request body, so a change to the document or to
/// a variable fails here rather than in front of a screen reader.
/// </summary>
public class IssueServiceTests
{
    private const string IssuesReply = """
    {"data":{"repository":{"issues":{"totalCount":2,"pageInfo":{"hasNextPage":false,"endCursor":"c-2"},"nodes":[
      {"number":412,"title":"NVDA reads the list twice","state":"OPEN","author":{"login":"octocat"},"updatedAt":"2026-12-21T09:15:00Z","labels":{"nodes":[{"name":"bug"},{"name":"a11y"}]},"comments":{"totalCount":3}},
      {"number":400,"title":"Old one","state":"CLOSED","author":null,"updatedAt":"2026-12-01T09:15:00Z","labels":{"nodes":[]},"comments":{"totalCount":0}}
    ]}}}}
    """;

    private const string EmptyIssuesReply =
        """{"data":{"repository":{"issues":{"totalCount":0,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[]}}}}""";

    private const string IssueDetailReply = """
    {"data":{"repository":{"issue":{
      "number":412,
      "title":"NVDA reads the list twice",
      "state":"CLOSED",
      "stateReason":"COMPLETED",
      "author":{"login":"octocat"},
      "createdAt":"2026-12-19T09:15:00Z",
      "updatedAt":"2026-12-21T09:15:00Z",
      "body":"Steps to reproduce.",
      "labels":{"nodes":[{"name":"bug"},{"name":"a11y"}]},
      "assignees":{"nodes":[{"login":"hubot"}]},
      "milestone":{"title":"v1"},
      "comments":{"totalCount":1,"pageInfo":{"hasNextPage":false,"endCursor":"cc-1"},"nodes":[
        {"author":{"login":"hubot"},"createdAt":"2026-12-20T09:15:00Z","body":"I agree."}
      ]}
    }}}}
    """;

    [Fact]
    public async Task Issues_AreMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssuesReply);

        var page = await service.GetIssuesAsync("octocat", "Hello-World", IssueQuery.First, CancellationToken.None);

        Assert.Equal(2, page.TotalCount);
        Assert.Null(page.NextCursor);

        var first = page.Items[0];
        Assert.Equal(412, first.Number);
        Assert.Equal("NVDA reads the list twice", first.Title);
        Assert.Equal(IssueState.Open, first.State);
        Assert.Equal("octocat", first.AuthorLogin);
        Assert.Equal(new[] { "bug", "a11y" }, first.Labels);
        Assert.Equal(3, first.CommentCount);

        var second = page.Items[1];
        Assert.Equal(IssueState.Closed, second.State);
        Assert.Equal(string.Empty, second.AuthorLogin);
        Assert.Empty(second.Labels);
    }

    [Fact]
    public async Task TheStateFilter_IsSentAsGitHubsEnum()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, EmptyIssuesReply);

        await service.GetIssuesAsync("octocat", "Hello-World", new IssueQuery(IssueState.Closed), CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var states = body.RootElement.GetProperty("variables").GetProperty("states");

        Assert.Equal(JsonValueKind.Array, states.ValueKind);
        Assert.Equal("CLOSED", states[0].GetString());
        Assert.Contains("orderBy: { field: UPDATED_AT, direction: DESC }", body.RootElement.GetProperty("query").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoStateFilter_SendsNoStateList()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, EmptyIssuesReply);

        await service.GetIssuesAsync("octocat", "Hello-World", IssueQuery.First, CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var states = body.RootElement.GetProperty("variables").GetProperty("states");

        Assert.Equal(JsonValueKind.Null, states.ValueKind);
    }

    [Theory]
    [InlineData(IssueSort.RecentlyUpdated, "UPDATED_AT", "DESC")]
    [InlineData(IssueSort.Newest, "CREATED_AT", "DESC")]
    [InlineData(IssueSort.Oldest, "CREATED_AT", "ASC")]
    [InlineData(IssueSort.MostCommented, "COMMENTS", "DESC")]
    public async Task EverySort_IsOneOfGitHubsOrderFields(IssueSort sort, string field, string direction)
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, EmptyIssuesReply);

        await service.GetIssuesAsync("octocat", "Hello-World", new IssueQuery(null, sort), CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        Assert.Contains("orderBy: { field: " + field + ", direction: " + direction + " }", query, StringComparison.Ordinal);
        Assert.DoesNotContain("__ORDER_", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCursor_IsSentSoTheNextPageStartsWhereTheLastOneStopped()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssuesReply);

        await service.GetIssuesAsync(
            "octocat",
            "Hello-World",
            new IssueQuery(null, IssueSort.RecentlyUpdated, new PagedRequest(PagedRequest.First.PageSize, "c-1")),
            CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("c-1", body.RootElement.GetProperty("variables").GetProperty("after").GetString());
    }

    [Fact]
    public async Task ARepositoryWithNoIssues_IsAnEmptyPage()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"repository":null}}""");

        var page = await service.GetIssuesAsync("octocat", "missing", IssueQuery.First, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [Fact]
    public async Task OneIssue_IsMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssueDetailReply);

        var detail = await service.GetIssueAsync("octocat", "Hello-World", 412, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("octocat/Hello-World", detail!.RepositoryFullName);
        Assert.Equal(412, detail.Number);
        Assert.Equal("NVDA reads the list twice", detail.Title);
        Assert.Equal(IssueState.Closed, detail.State);
        Assert.Equal(IssueStateReason.Completed, detail.StateReason);
        Assert.Equal("octocat", detail.AuthorLogin);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 9, 15, 0, TimeSpan.Zero), detail.CreatedAt);
        Assert.Equal("Steps to reproduce.", detail.Body);
        Assert.Equal(new[] { "bug", "a11y" }, detail.Labels);
        Assert.Equal(new[] { "hubot" }, detail.Assignees);
        Assert.Equal("v1", detail.MilestoneTitle);

        var comment = Assert.Single(detail.Comments);
        Assert.Equal("hubot", comment.AuthorLogin);
        Assert.Equal("I agree.", comment.Body);
    }

    [Fact]
    public async Task AnIssueTheAccountCannotSee_IsNullRatherThanAnEmptyIssue()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"repository":{"issue":null}}}""");

        Assert.Null(await service.GetIssueAsync("octocat", "Hello-World", 999, CancellationToken.None));
    }

    [Fact]
    public async Task MoreCommentsThanOnePage_AreAllReadInOrder()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"issue":{
          "number":412,"title":"Many comments","state":"OPEN","stateReason":null,"author":{"login":"octocat"},
          "createdAt":"2026-12-19T09:15:00Z","updatedAt":"2026-12-21T09:15:00Z","body":"",
          "labels":{"nodes":[]},"assignees":{"nodes":[]},"milestone":null,
          "comments":{"totalCount":2,"pageInfo":{"hasNextPage":true,"endCursor":"cc-1"},"nodes":[
            {"author":{"login":"first"},"createdAt":"2026-12-20T09:15:00Z","body":"one"}
          ]}
        }}}}
        """);
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"issue":{"comments":{"pageInfo":{"hasNextPage":false,"endCursor":"cc-2"},"nodes":[
          {"author":{"login":"second"},"createdAt":"2026-12-21T09:15:00Z","body":"two"}
        ]}}}}}
        """);

        var detail = await service.GetIssueAsync("octocat", "Hello-World", 412, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal(new[] { "first", "second" }, detail!.Comments.Select(comment => comment.AuthorLogin));
        Assert.Null(detail.StateReason);

        using var second = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.Equal("cc-1", second.RootElement.GetProperty("variables").GetProperty("after").GetString());
    }

    private static (GitHubIssueService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubIssueService(client), handler);
    }
}
