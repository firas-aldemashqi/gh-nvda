using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Issues;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The five writes the issue screens offer, checked at the wire: the address, the method and the body
/// GitHub documents for each one, and the two rules that matter more than any of them — a write is never
/// repeated, and a blank title or a blank comment never leaves the app at all.
///
/// The replies here are GitHub's own field names, so a change to a payload class or to an address fails
/// here instead of in front of a reader.
/// </summary>
public class IssueWriteServiceTests
{
    private const string CreatedIssueReply = """
    {"number":412,"html_url":"https://github.com/octocat/hello-world/issues/412",
     "labels":[{"name":"bug"}],"assignees":[{"login":"hubot"}]}
    """;

    private const string CreatedCommentReply =
        """{"id":9001,"html_url":"https://github.com/octocat/hello-world/issues/412#issuecomment-9001"}""";

    private const string UpdatedIssueReply = """
    {"number":412,"state":"closed","html_url":"https://github.com/octocat/hello-world/issues/412"}
    """;

    [Fact]
    public async Task CreatingAnIssueSendsTheTitleTheBodyTheLabelsAndTheAssignee()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, CreatedIssueReply);

        var draft = new NewIssueDraft("  NVDA reads the list twice  ", "Steps to reproduce.", new[] { "bug", "a11y" }, "hubot");

        var created = await service.CreateIssueAsync("octocat", "Hello-World", draft, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/Hello-World/issues", request.Uri.ToString());

        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("NVDA reads the list twice", body.RootElement.GetProperty("title").GetString());
        Assert.Equal("Steps to reproduce.", body.RootElement.GetProperty("body").GetString());
        Assert.Equal(new[] { "bug", "a11y" }, Strings(body.RootElement, "labels"));
        Assert.Equal(new[] { "hubot" }, Strings(body.RootElement, "assignees"));

        Assert.Equal(412, created.Number);
        Assert.Equal(new[] { "bug" }, created.Labels);
        Assert.Equal(new[] { "hubot" }, created.Assignees);
    }

    [Fact]
    public async Task AnIssueWithNoLabelsAndNoAssigneeSendsNeitherMember()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, """{"number":7,"html_url":"https://github.com/o/r/issues/7"}""");

        await service.CreateIssueAsync(
            "octocat",
            "hello-world",
            new NewIssueDraft("Only a title", null, Array.Empty<string>(), null),
            CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.False(body.RootElement.TryGetProperty("labels", out _));
        Assert.False(body.RootElement.TryGetProperty("assignees", out _));
        Assert.False(body.RootElement.TryGetProperty("body", out _));
    }

    [Fact]
    public async Task AnIssueWithNoTitleIsRejectedBeforeAnyRequestIsSent()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.CreateIssueAsync(
            "octocat",
            "hello-world",
            new NewIssueDraft("   ", "A body without a title", Array.Empty<string>(), null),
            CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ACommentGoesToTheIssuesCommentsAddress()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, CreatedCommentReply);

        var created = await service.AddCommentAsync("octocat", "hello-world", 412, "I can reproduce this.", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/issues/412/comments", request.Uri.ToString());

        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("I can reproduce this.", body.RootElement.GetProperty("body").GetString());
        Assert.Equal(9001, created.Id);
    }

    [Fact]
    public async Task AnEmptyCommentIsRejectedBeforeAnyRequestIsSent()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.AddCommentAsync("octocat", "hello-world", 412, "   ", CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task EditingACommentPatchesTheCommentsOwnAddress()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CreatedCommentReply);

        await service.UpdateCommentAsync("octocat", "hello-world", 9001, "Corrected text.", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/issues/comments/9001", request.Uri.ToString());

        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("Corrected text.", body.RootElement.GetProperty("body").GetString());
    }

    [Theory]
    [InlineData(IssueState.Closed, "closed")]
    [InlineData(IssueState.Open, "open")]
    public async Task ClosingAndReopeningSendTheOneStateMember(IssueState state, string expected)
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, UpdatedIssueReply);

        await service.SetIssueStateAsync("octocat", "hello-world", 412, state, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/issues/412", request.Uri.ToString());

        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal(expected, body.RootElement.GetProperty("state").GetString());

        // Only the state travels: a close may not change a title or a description on the way.
        Assert.Single(body.RootElement.EnumerateObject());
    }

    [Fact]
    public async Task AWriteIsNeverRepeated()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.InternalServerError, """{"message":"boom"}""");

        await Assert.ThrowsAsync<GitHubException>(() =>
            service.AddCommentAsync("octocat", "hello-world", 412, "text", CancellationToken.None));

        // One request, not three: a repeated POST can create the same comment twice.
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ACloseTheAccountMayNotDoArrivesAsAPermissionFailure()
    {
        var (service, handler) = Create();
        handler.Reply(
            HttpStatusCode.Forbidden,
            """{"message":"Resource not accessible by personal access token"}""",
            ("x-ratelimit-remaining", "4999"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.SetIssueStateAsync("octocat", "hello-world", 412, IssueState.Closed, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Permission, failure.Error.Kind);
    }

    [Fact]
    public async Task TheComposerReadsTheLabelsAndTheAssignableAccountsInOneRequest()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{
          "labels":{"nodes":[{"name":"bug"},{"name":"a11y"}]},
          "assignableUsers":{"nodes":[{"login":"octocat"},{"login":"hubot"}]}
        }}}
        """);

        var options = await service.GetComposerOptionsAsync("octocat", "hello-world", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        using var body = JsonDocument.Parse(request.Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;

        Assert.Contains("labels(first: $first)", query, StringComparison.Ordinal);
        Assert.Contains("assignableUsers(first: $first)", query, StringComparison.Ordinal);
        Assert.Equal("octocat", body.RootElement.GetProperty("variables").GetProperty("owner").GetString());

        Assert.Equal(new[] { "bug", "a11y" }, options.Labels);
        Assert.Equal(new[] { "octocat", "hubot" }, options.Assignees);
    }

    [Fact]
    public async Task ARepositoryWithNoLabelsOrAssigneesIsAnEmptyChoiceRatherThanAFailure()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"labels":{"nodes":[]},"assignableUsers":{"nodes":[]}}}}
        """);

        var options = await service.GetComposerOptionsAsync("octocat", "hello-world", CancellationToken.None);

        Assert.Empty(options.Labels);
        Assert.Empty(options.Assignees);
    }

    [Fact]
    public async Task OneIssueCarriesWhetherItCanBeUpdatedAndWhichCommentsAreTheViewersOwn()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"issue":{
          "number":412,"title":"A title","state":"OPEN","stateReason":null,"author":{"login":"octocat"},
          "createdAt":"2026-12-19T09:15:00Z","updatedAt":"2026-12-21T09:15:00Z","body":"",
          "labels":{"nodes":[]},"assignees":{"nodes":[]},"milestone":null,
          "viewerCanUpdate":false,
          "comments":{"totalCount":2,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[
            {"databaseId":9001,"viewerDidAuthor":true,"author":{"login":"octocat"},"createdAt":"2026-12-20T09:15:00Z","body":"mine"},
            {"databaseId":9002,"viewerDidAuthor":false,"author":{"login":"hubot"},"createdAt":"2026-12-21T09:15:00Z","body":"theirs"}
          ]}
        }}}}
        """);

        var detail = await service.GetIssueAsync("octocat", "hello-world", 412, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.False(detail!.ViewerCanUpdate);

        Assert.Equal(9001, detail.Comments[0].Id);
        Assert.True(detail.Comments[0].ViewerDidAuthor);

        Assert.Equal(9002, detail.Comments[1].Id);
        Assert.False(detail.Comments[1].ViewerDidAuthor);
    }

    private static string?[] Strings(JsonElement root, string property) =>
        root.GetProperty(property).EnumerateArray().Select(item => item.GetString()).ToArray();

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
