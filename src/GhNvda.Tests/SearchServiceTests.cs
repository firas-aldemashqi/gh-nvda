using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Search;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The search surface: which endpoint a kind reaches, what the qualifier does to the words, what a
/// reply turns into, where paging stops, and the two things a search must never do, put the token in a
/// URL or call a partial answer complete.
/// </summary>
public class SearchServiceTests
{
    private const string RepositoryReply = """
    {"total_count":2,"incomplete_results":false,"items":[
      {"id":1,"name":"hello-world","full_name":"octocat/hello-world","private":false,
       "description":"My first repository","default_branch":"main",
       "updated_at":"2026-12-20T10:00:00Z","owner":{"login":"octocat"}},
      {"id":2,"name":"secret","full_name":"octocat/secret","private":true,
       "description":null,"default_branch":"trunk",
       "updated_at":"2026-12-19T10:00:00Z","owner":{"login":"octocat"}}
    ]}
    """;

    private const string IssueReply = """
    {"total_count":2,"incomplete_results":true,"items":[
      {"number":12,"title":"Crash on start","state":"open","comments":3,
       "updated_at":"2026-12-20T10:00:00Z","user":{"login":"firas"},
       "repository_url":"https://api.github.com/repos/octocat/hello-world",
       "repository":{"full_name":"octocat/hello-world"}},
      {"number":34,"title":"Add search","state":"open","comments":0,
       "updated_at":"2026-12-21T10:00:00Z","user":{"login":"firas"},
       "repository_url":"https://api.github.com/repos/octocat/hello-world",
       "pull_request":{"merged_at":null}}
    ]}
    """;

    private const string CodeReply = """
    {"total_count":1,"incomplete_results":false,"items":[
      {"name":"app.cs","path":"src/app.cs","sha":"abc1234",
       "last_modified_at":"2026-12-18T10:00:00Z",
       "repository":{"full_name":"octocat/hello-world","default_branch":"main","private":false}}
    ]}
    """;

    [Fact]
    public async Task RepositorySearch_MapsEveryRowToTheRepositoryItIs()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RepositoryReply);

        var page = await service.SearchAsync(new SearchQuery("hello", SearchKind.Repositories), CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.False(page.Incomplete);
        Assert.Null(page.NextCursor);

        var first = page.Items[0];
        Assert.Equal(SearchKind.Repositories, first.Kind);
        Assert.Equal("octocat/hello-world", first.FullName);
        Assert.Equal("main", first.DefaultBranch);
        Assert.False(first.IsPrivate);
        Assert.Equal("My first repository", first.Description);
        Assert.NotNull(first.UpdatedAt);

        Assert.True(page.Items[1].IsPrivate);
        Assert.Equal("octocat/secret", page.Items[1].FullName);
    }

    [Fact]
    public async Task RepositorySearch_ReadsTheDocumentedEndpoint()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RepositoryReply);

        await service.SearchAsync(new SearchQuery("hello", SearchKind.Repositories), CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.example.test/search/repositories", request.Uri.GetLeftPart(UriPartial.Path));
        Assert.Contains("q=hello", Query(request));
        Assert.Contains("per_page=50", Query(request));
        Assert.Contains("page=1", Query(request));
    }

    [Fact]
    public async Task IssueSearch_AddsTheIssueQualifierToTheWords()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssueReply);

        await service.SearchAsync(new SearchQuery("crash", SearchKind.Issues), CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.example.test/search/issues", request.Uri.GetLeftPart(UriPartial.Path));
        Assert.Contains("q=crash is:issue", Query(request));
    }

    [Fact]
    public async Task PullRequestSearch_AddsThePullRequestQualifierToTheWords()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssueReply);

        await service.SearchAsync(new SearchQuery("search", SearchKind.PullRequests), CancellationToken.None);

        Assert.Contains("q=search is:pr", Query(handler.Requests[0]));
    }

    [Fact]
    public async Task CodeSearch_ReadsTheCodeEndpointWithTheWordsAlone()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CodeReply);

        var page = await service.SearchAsync(new SearchQuery("  OpenFile  ", SearchKind.Code), CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.example.test/search/code", request.Uri.GetLeftPart(UriPartial.Path));
        Assert.Contains("q=OpenFile", Query(request));
        Assert.DoesNotContain("is:issue", Query(request));
        Assert.Single(page.Items);
    }

    [Fact]
    public void AQueryThatNamesItsOwnKindIsNotGivenASecondQualifier()
    {
        // A query with both is:issue and is:pr matches nothing, so the words the user typed win and the
        // kind list does not add a second one.
        Assert.Equal("crash is:pr", GitHubSearchService.ComposeQuery("crash is:pr", SearchKind.Issues));
        Assert.Equal("crash is:issue", GitHubSearchService.ComposeQuery("crash is:issue", SearchKind.PullRequests));
        Assert.Equal("crash type:pr", GitHubSearchService.ComposeQuery("crash type:pr", SearchKind.Issues));
        Assert.Equal("crash is:pr", GitHubSearchService.ComposeQuery("crash is:pr", SearchKind.PullRequests));
    }

    [Fact]
    public void TheWordsAreTrimmedAndEmptyWordsAreRefused()
    {
        Assert.Equal("crash on start", GitHubSearchService.ComposeQuery("   crash on start  ", SearchKind.Code));
        Assert.Equal("crash is:issue", GitHubSearchService.ComposeQuery(" crash ", SearchKind.Issues));
        Assert.Throws<ArgumentException>(() => GitHubSearchService.ComposeQuery("   ", SearchKind.Repositories));
    }

    [Fact]
    public async Task AnEmptyQueryNeverReachesGitHub()
    {
        var (service, handler) = Create();

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SearchAsync(new SearchQuery("  ", SearchKind.Code), CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task EachRowSaysWhichKindItReallyIs()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssueReply);

        var page = await service.SearchAsync(new SearchQuery("x", SearchKind.Issues), CancellationToken.None);

        // The first result carries no pull_request object and is an issue; the second one does, so it is
        // a pull request whatever kind was asked for.
        Assert.Equal(SearchKind.Issues, page.Items[0].Kind);
        Assert.Equal(12, page.Items[0].Number);
        Assert.Equal(3, page.Items[0].CommentCount);
        Assert.Equal("firas", page.Items[0].AuthorLogin);
        Assert.Equal(SearchKind.PullRequests, page.Items[1].Kind);
        Assert.Equal(34, page.Items[1].Number);
    }

    [Fact]
    public async Task AnIssueWithoutAFullNameFallsBackToItsRepositoryUrl()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"total_count":1,"incomplete_results":false,"items":[
          {"number":7,"title":"No repository object","comments":0,
           "updated_at":"2026-12-20T10:00:00Z","user":{"login":"firas"},
           "repository_url":"https://api.github.com/repos/octocat/hello-world"}
        ]}
        """);

        var page = await service.SearchAsync(new SearchQuery("x", SearchKind.Issues), CancellationToken.None);

        Assert.Equal("octocat/hello-world", page.Items[0].FullName);
        Assert.True(page.Items[0].HasRepository);
    }

    [Fact]
    public async Task AnIssueWithNoRepositoryAtAllKeepsItsRowAndSaysSo()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"total_count":1,"incomplete_results":false,"items":[
          {"number":7,"title":"Nowhere","comments":0,"updated_at":"2026-12-20T10:00:00Z"}
        ]}
        """);

        var page = await service.SearchAsync(new SearchQuery("x", SearchKind.Issues), CancellationToken.None);

        var row = Assert.Single(page.Items);
        Assert.False(row.HasRepository);
        Assert.Equal(string.Empty, row.FullName);
        Assert.Equal(7, row.Number);
    }

    [Fact]
    public async Task CodeSearch_CarriesTheDefaultBranchSoTheFileCanBeOpened()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CodeReply);

        var page = await service.SearchAsync(new SearchQuery("open", SearchKind.Code), CancellationToken.None);

        var row = Assert.Single(page.Items);
        Assert.Equal(SearchKind.Code, row.Kind);
        Assert.Equal("src/app.cs", row.Path);
        Assert.Equal("app.cs", row.Title);
        Assert.Equal("octocat/hello-world", row.FullName);
        Assert.Equal("main", row.DefaultBranch);
    }

    [Fact]
    public async Task TheSecondPageIsAskedForByPageNumber()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"total_count":120,"incomplete_results":false,"items":[
          {"name":"hello-world","full_name":"octocat/hello-world","private":false,
           "default_branch":"main","updated_at":"2026-12-20T10:00:00Z"}
        ]}
        """);

        var first = await service.SearchAsync(new SearchQuery("hello", SearchKind.Repositories), CancellationToken.None);

        Assert.Equal("2", first.NextCursor);
        Assert.Equal(120, first.TotalCount);

        handler.Reply(HttpStatusCode.OK, """
        {"total_count":120,"incomplete_results":false,"items":[
          {"name":"hello-world","full_name":"octocat/hello-world","private":false,
           "default_branch":"main","updated_at":"2026-12-20T10:00:00Z"}
        ]}
        """);

        await service.SearchAsync(
            new SearchQuery("hello", SearchKind.Repositories, new PagedRequest(50, first.NextCursor)),
            CancellationToken.None);

        Assert.Contains("page=2", Query(handler.Requests[1]));
    }

    [Fact]
    public async Task NoNextPageIsOfferedPastTheThousandthResult()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"total_count":5000,"incomplete_results":false,"items":[
          {"name":"a","full_name":"o/a","private":false,"default_branch":"main","updated_at":"2026-12-20T10:00:00Z"}
        ]}
        """);

        // The twenty-first page of fifty rows is past GitHub's 1,000-result ceiling for one search.
        var page = await service.SearchAsync(
            new SearchQuery("x", SearchKind.Repositories, new PagedRequest(50, "21")),
            CancellationToken.None);

        Assert.Null(page.NextCursor);
        Assert.Equal(5000, page.TotalCount);
    }

    [Fact]
    public async Task AnEmptyAnswerIsAZeroCountAndNoRows()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"total_count":0,"incomplete_results":false,"items":[]}""");

        var page = await service.SearchAsync(new SearchQuery("nothing", SearchKind.Code), CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
        Assert.Null(page.NextCursor);
        Assert.False(page.Incomplete);
    }

    [Fact]
    public async Task APartialAnswerIsMarkedIncomplete()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, IssueReply);

        var page = await service.SearchAsync(new SearchQuery("x", SearchKind.Issues), CancellationToken.None);

        Assert.True(page.Incomplete);
    }

    [Fact]
    public async Task AFailureArrivesClassifiedAndTheTokenStaysInItsHeader()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => service.SearchAsync(new SearchQuery("hello", SearchKind.Repositories), CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("Bearer gho_stub_token", request.Header("Authorization"));
        Assert.DoesNotContain("gho_stub_token", request.Uri.ToString());
        Assert.DoesNotContain("gho_stub_token", Query(request));
    }

    [Fact]
    public async Task AStoppedSearchArrivesAsACanceledFailure()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RepositoryReply);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => service.SearchAsync(new SearchQuery("hello", SearchKind.Repositories), cts.Token));

        Assert.Equal(GitHubErrorKind.Canceled, failure.Error.Kind);
    }

    [Fact]
    public void AnotherPageIsOnlyForTheSearchTheRowsCameFrom()
    {
        var shown = new ShownSearch("crash", SearchKind.Issues);

        Assert.True(shown.Matches("crash", SearchKind.Issues));

        // Same words, another kind: a page of issues under a pull request list would be a different
        // search wearing the same words.
        Assert.False(shown.Matches("crash", SearchKind.PullRequests));

        // Same kind, edited words: the reader has typed a new search and has not run it yet.
        Assert.False(shown.Matches("crash on start", SearchKind.Issues));
        Assert.False(shown.Matches("Crash", SearchKind.Issues));
    }

    [Fact]
    public void EachKindReadsItsOwnEndpoint()
    {
        Assert.Equal("search/repositories", GitHubSearchService.PathFor(SearchKind.Repositories));
        Assert.Equal("search/issues", GitHubSearchService.PathFor(SearchKind.Issues));
        Assert.Equal("search/issues", GitHubSearchService.PathFor(SearchKind.PullRequests));
        Assert.Equal("search/code", GitHubSearchService.PathFor(SearchKind.Code));
    }

    /// <summary>The query string with its escapes undone, so a test can read the words that were sent.</summary>
    private static string Query(StubRequest request) => Uri.UnescapeDataString(request.Uri.Query);

    private static (GitHubSearchService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubSearchService(client), handler);
    }
}
