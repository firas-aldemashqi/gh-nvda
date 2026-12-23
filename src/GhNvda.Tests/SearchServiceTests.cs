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

    private const string CommitReply = """
    {"total_count":1,"incomplete_results":false,"items":[
      {"sha":"bb4cc8d3b2e14b3af5df699876dd4ff3acd00b7f",
       "commit":{"message":"Create styles.css\n\nbody","author":{"date":"2014-02-04T14:38:36-08:00","name":"The Octocat"},
                 "committer":{"date":"2014-02-12T15:18:55-08:00","name":"The Octocat"}},
       "author":{"login":"octocat"},
       "repository":{"full_name":"octocat/Spoon-Knife","private":false,"default_branch":"master"}}
    ]}
    """;

    private const string AccountReply = """
    {"total_count":2,"incomplete_results":false,"items":[
      {"login":"octocat","id":1,"type":"User","score":105.5},
      {"login":"sham-collective","id":2,"type":"Organization","score":3.1}
    ]}
    """;

    [Fact]
    public async Task ACommitSearchMapsTheHashItsTitleItsAuthorAndItsRepository()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitReply);

        var page = await service.SearchAsync(new SearchQuery("styles", SearchKind.Commits), CancellationToken.None);

        var hit = Assert.Single(page.Items);
        Assert.Equal(SearchKind.Commits, hit.Kind);
        Assert.Equal("octocat", hit.Owner);
        Assert.Equal("Spoon-Knife", hit.Name);
        Assert.Equal("bb4cc8d3b2e14b3af5df699876dd4ff3acd00b7f", hit.Sha);
        Assert.Equal("Create styles.css", hit.Title);
        Assert.Equal("octocat", hit.AuthorLogin);
        Assert.Equal("search/commits", GitHubSearchService.PathFor(SearchKind.Commits));
    }

    [Fact]
    public async Task AnAccountSearchSaysWhichRowIsAPersonAndWhichIsAnOrganization()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, AccountReply);

        var page = await service.SearchAsync(new SearchQuery("sham", SearchKind.Users), CancellationToken.None);

        Assert.Equal(2, page.Items.Count);

        // The kind comes from the reply: a row that said "user" about an organization would be the one
        // mistake this screen cannot make.
        Assert.Equal(SearchKind.Users, page.Items[0].Kind);
        Assert.Equal(SearchKind.Organizations, page.Items[1].Kind);
        Assert.Equal("sham-collective", page.Items[1].Title);
        Assert.False(page.Items[1].HasRepository);

        Assert.Equal("search/users", GitHubSearchService.PathFor(SearchKind.Users));
        Assert.Equal("search/users", GitHubSearchService.PathFor(SearchKind.Organizations));
    }

    [Fact]
    public async Task EachAccountKindAsksForItsOwnKindOfAccount()
    {
        var (users, usersHandler) = Create();
        usersHandler.Reply(HttpStatusCode.OK, AccountReply);
        await users.SearchAsync(new SearchQuery("sham", SearchKind.Users), CancellationToken.None);

        var (organizations, organizationsHandler) = Create();
        organizationsHandler.Reply(HttpStatusCode.OK, AccountReply);
        await organizations.SearchAsync(new SearchQuery("sham", SearchKind.Organizations), CancellationToken.None);

        Assert.Contains("type:user", Query(usersHandler.Requests[0]), StringComparison.Ordinal);
        Assert.Contains("type:org", Query(organizationsHandler.Requests[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheQualifiersAKindDocumentsReachTheQuery()
    {
        var filters = new SearchQualifiers(
            Repository: "octocat/hello-world",
            User: "octocat",
            Organization: "github",
            Language: "csharp",
            State: "open",
            Author: "firas",
            Label: "bug");

        // Issue search documents all seven.
        var issues = GitHubSearchService.ComposeQuery("crash", SearchKind.Issues, filters);

        Assert.Contains("is:issue", issues, StringComparison.Ordinal);
        Assert.Contains("repo:octocat/hello-world", issues, StringComparison.Ordinal);
        Assert.Contains("user:octocat", issues, StringComparison.Ordinal);
        Assert.Contains("org:github", issues, StringComparison.Ordinal);
        Assert.Contains("language:csharp", issues, StringComparison.Ordinal);
        Assert.Contains("state:open", issues, StringComparison.Ordinal);
        Assert.Contains("author:firas", issues, StringComparison.Ordinal);
        Assert.Contains("label:bug", issues, StringComparison.Ordinal);

        // Code search documents no state, no author and no label.
        var code = GitHubSearchService.ComposeQuery("crash", SearchKind.Code, filters);

        Assert.DoesNotContain("state:", code, StringComparison.Ordinal);
        Assert.DoesNotContain("author:", code, StringComparison.Ordinal);
        Assert.DoesNotContain("label:", code, StringComparison.Ordinal);
        Assert.Contains("language:csharp", code, StringComparison.Ordinal);

        // Commit search documents the author but neither the state nor the label.
        var commits = GitHubSearchService.ComposeQuery("crash", SearchKind.Commits, filters);

        Assert.Contains("author:firas", commits, StringComparison.Ordinal);
        Assert.DoesNotContain("state:", commits, StringComparison.Ordinal);
        Assert.DoesNotContain("label:", commits, StringComparison.Ordinal);
    }

    [Fact]
    public void AQualifierAKindCannotUseIsNamedRatherThanDroppedSilently()
    {
        var filters = new SearchQualifiers(Label: "bug", Author: "firas", Language: "csharp");

        var ignored = filters.IgnoredBy(SearchKind.Code);

        Assert.Equal(new[] { SearchQualifier.Author, SearchQualifier.Label }, ignored);

        // Nothing is named when the kind can use everything that was filled in.
        Assert.Empty(filters.IgnoredBy(SearchKind.Issues));
    }

    [Fact]
    public void AValueWithASpaceIsQuotedAndAQuoteOfItsOwnIsRemoved()
    {
        var spaced = GitHubSearchService.ComposeQuery(
            "crash",
            SearchKind.Issues,
            new SearchQualifiers(Label: "help wanted"));

        Assert.Contains("label:\"help wanted\"", spaced, StringComparison.Ordinal);

        var quoted = GitHubSearchService.ComposeQuery(
            "crash",
            SearchKind.Issues,
            new SearchQualifiers(Label: "say \"hi\""));

        Assert.Contains("label:\"say hi\"", quoted, StringComparison.Ordinal);
    }

    [Fact]
    public void AMergedPullRequestIsIsMergedAndNotAState()
    {
        var merged = GitHubSearchService.ComposeQuery(
            "fix",
            SearchKind.PullRequests,
            new SearchQualifiers(State: "merged"));

        Assert.Contains("is:merged", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("state:merged", merged, StringComparison.Ordinal);

        var open = GitHubSearchService.ComposeQuery(
            "fix",
            SearchKind.PullRequests,
            new SearchQualifiers(State: "open"));

        Assert.Contains("state:open", open, StringComparison.Ordinal);
    }

    [Fact]
    public void AQualifierAloneCanCarryASearchExceptInCode()
    {
        var filters = new SearchQualifiers(Organization: "github");

        // An organization's repositories are a search with no words: that is how an organization row opens.
        Assert.True(SearchQueryRules.CanRun(string.Empty, SearchKind.Repositories, filters));
        Assert.Equal("org:github", GitHubSearchService.ComposeQuery(string.Empty, SearchKind.Repositories, filters));

        // GitHub refuses a code search with no term, so the app refuses it before spending a request.
        Assert.False(SearchQueryRules.CanRun(string.Empty, SearchKind.Code, filters));
        Assert.Throws<ArgumentException>(() =>
            GitHubSearchService.ComposeQuery(string.Empty, SearchKind.Code, filters));

        // Nothing to send at all is still nothing to send.
        Assert.False(SearchQueryRules.CanRun("   ", SearchKind.Issues, SearchQualifiers.None));
        Assert.Throws<ArgumentException>(() =>
            GitHubSearchService.ComposeQuery("   ", SearchKind.Issues, SearchQualifiers.None));
    }

    [Fact]
    public void TheQualifiersTravelWithTheSearchSoAPageCannotLandUnderAnotherOne()
    {
        var shown = new ShownSearch("crash", SearchKind.Issues, "label:bug");

        Assert.True(shown.Matches("crash", SearchKind.Issues, "label:bug"));
        Assert.False(shown.Matches("crash", SearchKind.Issues, "label:crash"));
        Assert.False(shown.Matches("crash", SearchKind.Issues));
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
