using System.Globalization;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Search;

/// <summary>
/// Search through GitHub's REST search endpoints, one kind per endpoint, all four through the one API
/// client so the token, the headers, the retries, the ETag cache and the rate-limit snapshot are the
/// same ones every other call in the app uses.
///
/// Why REST and not GraphQL, which carries the rest of the app's reads: the GraphQL search type has no
/// code search, so a GraphQL answer would cover three of the four kinds and leave the fourth on REST.
/// One shape for all four is worth more here than one transport for three of them. Each address, field
/// and limit below is from GitHub's own documentation:
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-repositories
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-issues-and-pull-requests
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-code
///
/// Three facts from those pages decide the shape of this class:
///   - GitHub serves at most 1,000 results per search and at most 100 per page, so paging stops there
///     instead of asking for a page that cannot exist.
///   - issue search covers issues and pull requests in one endpoint, and <c>is:issue</c> / <c>is:pr</c>
///     are the documented qualifiers that tell them apart:
///     https://docs.github.com/en/search-github/searching-on-github/searching-issues-and-pull-requests
///   - a query that ran past GitHub's time limit comes back with the results it already had and
///     <c>incomplete_results</c> set, which the screen says rather than hiding.
///   - only the default branch is indexed for code search, and that endpoint requires authentication:
///     https://docs.github.com/en/search-github/searching-on-github/searching-code
///
/// Rate limits: authenticated search allows 30 requests per minute, except code search, which allows 10
/// and requires a token. The screen fires one request per deliberate action, never per keystroke, which
/// is what keeps a search inside that budget.
/// </summary>
public sealed class GitHubSearchService : ISearchService
{
    /// <summary>The largest page GitHub serves.</summary>
    public const int MaxPageSize = 100;

    /// <summary>The most results one search can return, whatever the total says.</summary>
    public const int MaxResults = 1000;

    /// <summary>The qualifier that narrows issue search to issues, as GitHub documents it.</summary>
    public const string IssueQualifier = "is:issue";

    /// <summary>The qualifier that narrows issue search to pull requests, as GitHub documents it.</summary>
    public const string PullRequestQualifier = "is:pr";

    private const string RepositoriesPath = "search/repositories";

    private const string IssuesPath = "search/issues";

    private const string CodePath = "search/code";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubSearchService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<SearchPage> SearchAsync(SearchQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var page = query.Request;
        var pageNumber = PageNumber(page.Cursor);
        var perPage = Math.Clamp(page.PageSize, 1, MaxPageSize);

        var parameters = new Dictionary<string, string?>
        {
            ["q"] = ComposeQuery(query.Text, query.Kind),
            ["per_page"] = perPage.ToString(CultureInfo.InvariantCulture),
            ["page"] = pageNumber.ToString(CultureInfo.InvariantCulture),
        };

        switch (query.Kind)
        {
            case SearchKind.Repositories:
            {
                var envelope = await _client
                    .GetAsync<SearchEnvelope<RepositoryItem>>(RepositoriesPath, parameters, ct)
                    .ConfigureAwait(false);

                return BuildPage(envelope, pageNumber, perPage, MapRepository);
            }

            case SearchKind.Issues:
            case SearchKind.PullRequests:
            {
                var envelope = await _client
                    .GetAsync<SearchEnvelope<IssueItem>>(IssuesPath, parameters, ct)
                    .ConfigureAwait(false);

                return BuildPage(envelope, pageNumber, perPage, MapIssue);
            }

            case SearchKind.Code:
            {
                var envelope = await _client
                    .GetAsync<SearchEnvelope<CodeItem>>(CodePath, parameters, ct)
                    .ConfigureAwait(false);

                return BuildPage(envelope, pageNumber, perPage, MapCode);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(query), query.Kind, "This kind of search has no endpoint.");
        }
    }

    /// <summary>
    /// The words sent to GitHub: what the user typed, trimmed, plus the one qualifier a kind needs.
    /// A query that already names its own kind with a qualifier is left exactly as typed, because a
    /// query with both <c>is:issue</c> and <c>is:pr</c> matches nothing: the user's own words win over
    /// the kind list, and the row still says what each result really is.
    /// </summary>
    public static string ComposeQuery(string text, SearchKind kind)
    {
        var trimmed = (text ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            throw new ArgumentException("A search needs at least one word.", nameof(text));
        }

        var qualifier = kind switch
        {
            SearchKind.Issues => IssueQualifier,
            SearchKind.PullRequests => PullRequestQualifier,
            _ => null,
        };

        if (qualifier is null || NamesItsOwnKind(trimmed))
        {
            return trimmed;
        }

        return trimmed + " " + qualifier;
    }

    /// <summary>The endpoint a kind is read from, for the documentation and the tests.</summary>
    public static string PathFor(SearchKind kind) => kind switch
    {
        SearchKind.Repositories => RepositoriesPath,
        SearchKind.Issues or SearchKind.PullRequests => IssuesPath,
        SearchKind.Code => CodePath,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of search has no endpoint."),
    };

    /// <summary>
    /// True when the query already carries one of the four qualifiers that decide issue or pull request.
    /// A token is compared whole, so a word that merely contains "is:pr" is not mistaken for it.
    /// </summary>
    private static bool NamesItsOwnKind(string query)
    {
        foreach (var token in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Equals(IssueQualifier, StringComparison.OrdinalIgnoreCase)
                || token.Equals(PullRequestQualifier, StringComparison.OrdinalIgnoreCase)
                || token.Equals("type:issue", StringComparison.OrdinalIgnoreCase)
                || token.Equals("type:pr", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int PageNumber(string? cursor) =>
        int.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page) && page > 0 ? page : 1;

    /// <summary>
    /// Turns one reply into one page: the rows that could be described, the count GitHub reported, and
    /// the next page only while there is a result GitHub is still willing to serve.
    /// </summary>
    private static SearchPage BuildPage<T>(
        SearchEnvelope<T> envelope,
        int pageNumber,
        int perPage,
        Func<T, SearchHit?> map)
    {
        var hits = new List<SearchHit>();

        foreach (var item in envelope.Items ?? new List<T>())
        {
            var hit = map(item);

            if (hit is not null)
            {
                hits.Add(hit);
            }
        }

        var total = Math.Max(envelope.TotalCount, hits.Count);
        var loaded = ((pageNumber - 1) * perPage) + hits.Count;
        var next = hits.Count > 0 && loaded < Math.Min(total, MaxResults)
            ? (pageNumber + 1).ToString(CultureInfo.InvariantCulture)
            : null;

        return new SearchPage(new PagedResult<SearchHit>(hits, next, total), envelope.IncompleteResults);
    }

    private static SearchHit? MapRepository(RepositoryItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Name))
        {
            return null;
        }

        var (owner, name) = Split(item.FullName, item.Owner?.Login, item.Name!);

        return new SearchHit(
            SearchKind.Repositories,
            owner,
            name,
            name,
            IsPrivate: item.Private,
            UpdatedAt: item.UpdatedAt,
            DefaultBranch: item.DefaultBranch,
            Description: item.Description);
    }

    /// <summary>
    /// One issue or pull request. The kind comes from the reply, not from the kind that was asked for:
    /// GitHub says which one a result is by whether it carries a <c>pull_request</c> object, and a row
    /// that said "issue" about a pull request would be the one mistake this screen cannot make.
    /// </summary>
    private static SearchHit? MapIssue(IssueItem item)
    {
        if (item.Number <= 0)
        {
            return null;
        }

        var (owner, name) = Split(item.Repository?.FullName, null, null);

        if (owner.Length == 0)
        {
            (owner, name) = SplitFromUrl(item.RepositoryUrl);
        }

        return new SearchHit(
            item.PullRequest is null ? SearchKind.Issues : SearchKind.PullRequests,
            owner,
            name,
            item.Title ?? string.Empty,
            Number: item.Number,
            AuthorLogin: item.User?.Login,
            UpdatedAt: item.UpdatedAt,
            CommentCount: item.Comments);
    }

    private static SearchHit? MapCode(CodeItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Path))
        {
            return null;
        }

        var (owner, name) = Split(item.Repository?.FullName, null, null);

        return new SearchHit(
            SearchKind.Code,
            owner,
            name,
            item.Name ?? LastSegment(item.Path!),
            Path: item.Path,
            IsPrivate: item.Repository?.Private ?? false,
            UpdatedAt: item.LastModifiedAt,
            DefaultBranch: item.Repository?.DefaultBranch);
    }

    /// <summary>
    /// Splits "owner/name" into its two halves, preferring the full name GitHub sent and falling back to
    /// the owner object beside it. A reply without either leaves both halves empty, and the row then
    /// says in Arabic that GitHub named no repository rather than inventing one.
    /// </summary>
    private static (string Owner, string Name) Split(string? fullName, string? ownerLogin, string? name)
    {
        if (!string.IsNullOrWhiteSpace(fullName))
        {
            var cut = fullName!.IndexOf('/');

            if (cut > 0 && cut < fullName.Length - 1)
            {
                return (fullName[..cut], fullName[(cut + 1)..]);
            }
        }

        return (ownerLogin ?? string.Empty, name ?? string.Empty);
    }

    /// <summary>
    /// The repository out of an issue search result's <c>repository_url</c>, which GitHub always sends:
    /// "https://api.github.com/repos/owner/name". Anything else is not guessed at.
    /// </summary>
    private static (string Owner, string Name) SplitFromUrl(string? repositoryUrl)
    {
        if (string.IsNullOrWhiteSpace(repositoryUrl))
        {
            return (string.Empty, string.Empty);
        }

        var trimmed = repositoryUrl!.TrimEnd('/');
        var last = trimmed.LastIndexOf('/');
        var secondLast = last > 0 ? trimmed.LastIndexOf('/', last - 1) : -1;

        if (last <= 0 || secondLast <= 0 || last == trimmed.Length - 1)
        {
            return (string.Empty, string.Empty);
        }

        return (trimmed[(secondLast + 1)..last], trimmed[(last + 1)..]);
    }

    private static string LastSegment(string path)
    {
        var cut = path.LastIndexOf('/');
        return cut >= 0 && cut < path.Length - 1 ? path[(cut + 1)..] : path;
    }

    /// <summary>The envelope every search endpoint answers with.</summary>
    internal sealed class SearchEnvelope<T>
    {
        [JsonPropertyName("total_count")]
        public int TotalCount { get; set; }

        [JsonPropertyName("incomplete_results")]
        public bool IncompleteResults { get; set; }

        [JsonPropertyName("items")]
        public List<T>? Items { get; set; }
    }

    /// <summary>One repository search result, as far as a row reads it.</summary>
    internal sealed class RepositoryItem
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }

        [JsonPropertyName("private")]
        public bool Private { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("default_branch")]
        public string? DefaultBranch { get; set; }

        [JsonPropertyName("updated_at")]
        public DateTimeOffset? UpdatedAt { get; set; }

        [JsonPropertyName("owner")]
        public ActorItem? Owner { get; set; }
    }

    /// <summary>One issue or pull request search result.</summary>
    internal sealed class IssueItem
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("comments")]
        public int Comments { get; set; }

        [JsonPropertyName("updated_at")]
        public DateTimeOffset? UpdatedAt { get; set; }

        [JsonPropertyName("repository_url")]
        public string? RepositoryUrl { get; set; }

        [JsonPropertyName("repository")]
        public RepositoryRefItem? Repository { get; set; }

        /// <summary>Present only when the result is a pull request; its contents are not read.</summary>
        [JsonPropertyName("pull_request")]
        public PullRequestRefItem? PullRequest { get; set; }

        [JsonPropertyName("user")]
        public ActorItem? User { get; set; }
    }

    /// <summary>One code search result: the file, where it lives, and the branch it was found at.</summary>
    internal sealed class CodeItem
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("last_modified_at")]
        public DateTimeOffset? LastModifiedAt { get; set; }

        [JsonPropertyName("repository")]
        public RepositoryRefItem? Repository { get; set; }
    }

    /// <summary>The repository a code or issue result belongs to.</summary>
    internal sealed class RepositoryRefItem
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }

        [JsonPropertyName("default_branch")]
        public string? DefaultBranch { get; set; }

        [JsonPropertyName("private")]
        public bool Private { get; set; }
    }

    /// <summary>A user or an owner, read only for the login.</summary>
    internal sealed class ActorItem
    {
        [JsonPropertyName("login")]
        public string? Login { get; set; }
    }

    /// <summary>
    /// The pull request marker of an issue result. Nothing in it is shown; its presence is what says
    /// the result is a pull request, which is why it is read at all.
    /// </summary>
    internal sealed class PullRequestRefItem
    {
        [JsonPropertyName("merged_at")]
        public DateTimeOffset? MergedAt { get; set; }
    }
}
