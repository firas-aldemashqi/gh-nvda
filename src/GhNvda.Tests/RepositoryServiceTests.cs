using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Repositories;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The repository service: what GitHub's GraphQL answers turn into, and what the app asks for. The
/// replies below are shaped like GitHub's own schema for these fields.
/// </summary>
public class RepositoryServiceTests
{
    private const string RepositoriesReply = """
    {"data":{"viewer":{"repositories":{"totalCount":2,"pageInfo":{"hasNextPage":true,"endCursor":"cursor-1"},"nodes":[
      {"databaseId":1296269,"name":"Hello-World","owner":{"login":"octocat"},"description":"This your first repo","isPrivate":false,"defaultBranchRef":{"name":"main"},"primaryLanguage":{"name":"C#"},"stargazerCount":80,"updatedAt":"2026-12-20T10:30:00Z"},
      {"databaseId":2,"name":"empty-repo","owner":{"login":"octocat"},"description":null,"isPrivate":true,"defaultBranchRef":null,"primaryLanguage":null,"stargazerCount":0,"updatedAt":"2026-12-19T08:00:00Z"}
    ]}}}}
    """;

    [Fact]
    public async Task TheList_IsMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RepositoriesReply);

        var page = await service.GetMyRepositoriesAsync(PagedRequest.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal("cursor-1", page.NextCursor);

        var first = page.Items[0];
        Assert.Equal(1296269, first.Id);
        Assert.Equal("octocat/Hello-World", first.FullName);
        Assert.Equal("This your first repo", first.Description);
        Assert.False(first.IsPrivate);
        Assert.Equal("main", first.DefaultBranch);
        Assert.Equal("C#", first.PrimaryLanguage);
        Assert.Equal(80, first.StarCount);
        Assert.Equal(DateTimeOffset.Parse("2026-12-20T10:30:00Z"), first.UpdatedAt);

        var second = page.Items[1];
        Assert.True(second.IsPrivate);
        Assert.Equal(string.Empty, second.DefaultBranch);
        Assert.Null(second.PrimaryLanguage);
    }

    [Fact]
    public async Task TheLastPage_HasNoNextCursor()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"viewer":{"repositories":{"totalCount":1,"pageInfo":{"hasNextPage":false,"endCursor":"cursor-9"},"nodes":[]}}}}
        """);

        var page = await service.GetMyRepositoriesAsync(PagedRequest.First, CancellationToken.None);

        Assert.Null(page.NextCursor);
        Assert.Empty(page.Items);
        Assert.Equal(1, page.TotalCount);
    }

    [Fact]
    public async Task TheQueryAsksForTheDocumentedFieldsAndAValidPageSize()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"viewer":{"repositories":{"totalCount":0,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[]}}}}""");

        await service.GetMyRepositoriesAsync(new PagedRequest(500, "cursor-1"), CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.example.test/graphql", request.Uri.ToString());

        using var body = JsonDocument.Parse(request.Body!);
        var query = body.RootElement.GetProperty("query").GetString()!;
        var variables = body.RootElement.GetProperty("variables");

        Assert.Contains("viewer", query, StringComparison.Ordinal);
        Assert.Contains("repositories(", query, StringComparison.Ordinal);
        Assert.Contains("databaseId", query, StringComparison.Ordinal);
        Assert.Contains("defaultBranchRef { name }", query, StringComparison.Ordinal);
        Assert.Contains("primaryLanguage { name }", query, StringComparison.Ordinal);
        Assert.Contains("stargazerCount", query, StringComparison.Ordinal);
        Assert.Contains("orderBy: { field: UPDATED_AT, direction: DESC }", query, StringComparison.Ordinal);

        // GitHub serves at most 100 nodes per page.
        Assert.Equal(100, variables.GetProperty("first").GetInt32());
        Assert.Equal("cursor-1", variables.GetProperty("after").GetString());
    }

    [Fact]
    public async Task OneRepository_IsReadByOwnerAndName()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"databaseId":1296269,"name":"Hello-World","owner":{"login":"octocat"},"description":"x","isPrivate":false,"defaultBranchRef":{"name":"main"},"primaryLanguage":null,"stargazerCount":1,"updatedAt":"2026-12-20T10:30:00Z"}}}
        """);

        var repository = await service.GetRepositoryAsync("octocat", "Hello-World", CancellationToken.None);

        Assert.NotNull(repository);
        Assert.Equal("octocat/Hello-World", repository!.FullName);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Contains("repository(owner: $owner, name: $name)", body.RootElement.GetProperty("query").GetString()!, StringComparison.Ordinal);
        Assert.Equal("octocat", body.RootElement.GetProperty("variables").GetProperty("owner").GetString());
        Assert.Equal("Hello-World", body.RootElement.GetProperty("variables").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ARepositoryThatIsNotVisible_IsNullNotAnError()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"repository":null}}""");

        var repository = await service.GetRepositoryAsync("octocat", "missing", CancellationToken.None);

        Assert.Null(repository);
    }

    private static (GitHubRepositoryService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubRepositoryService(client), handler);
    }
}
