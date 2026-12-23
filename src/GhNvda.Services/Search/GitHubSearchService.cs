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
/// code search and no commit search, so a GraphQL answer would cover part of the kinds and leave the rest
/// on REST. One shape for all seven is worth more here than one transport for some of them. Each address,
/// field and limit below is from GitHub's own documentation:
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-repositories
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-issues-and-pull-requests
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-code
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-commits
///   https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#search-users
///
/// Four facts from those pages decide the shape of this class:
///   - GitHub serves at most 1,000 results per search and at most 100 per page, so paging stops there
///     instead of asking for a page that cannot exist.
///   - issue search covers issues and pull requests in one endpoint, and <c>is:issue</c> / <c>is:pr</c>
///     are the documented qualifiers that tell them apart:
///     https://docs.github.com/en/search-github/searching-on-github/searching-issues-and-pull-requests
///   - a query that ran past GitHub's time limit comes back with the results it already had and
///     <c>incomplete_results</c> set, which the screen says rather than hiding.
///   - only the default branch is indexed for code search, and that endpoint requires authentication:
///     https://docs.github.com/en/search-github/searching-on-github/searching-code
///   - accounts are one endpoint with a qualifier: <c>type:user</c> and <c>type:org</c> are what tell a
///     person from an organization, exactly as <c>is:issue</c> and <c>is:pr</c> tell an issue from a pull
///     request:
///     https://docs.github.com/en/search-github/searching-on-github/searching-users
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

    /// <summary>The qualifier that narrows account search to personal accounts.</summary>
    public const string UserQualifier = "type:user";

    /// <summary>The qualifier that narrows account search to organizations.</summary>
    public const string OrganizationQualifier = "type:org";

    private const string RepositoriesPath = "search/repositories";

    private const string IssuesPath = "search/issues";

    private const string CodePath = "search/code";

    private const string CommitsPath = "search/commits";

    private const string UsersPath = "search/users";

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
            ["q"] = ComposeQuery(query.Text, query.Kind, query.Filters),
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

            case SearchKind.Commits:
            {
                var envelope = await _client
                    .GetAsync<SearchEnvelope<CommitItem>>(CommitsPath, parameters, ct)
                    .ConfigureAwait(false);

                return BuildPage(envelope, pageNumber, perPage, MapCommit);
            }

            case SearchKind.Users:
            case SearchKind.Organizations:
            {
                var envelope = await _client
                    .GetAsync<SearchEnvelope<AccountItem>>(UsersPath, parameters, ct)
                    .ConfigureAwait(false);

                return BuildPage(envelope, pageNumber, perPage, MapAccount);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(query), query.Kind, "This kind of search has no endpoint.");
        }
    }

    /// <summary>
    /// The words sent to GitHub for a kind with no qualifiers of the reader's own. Kept as its own
    /// overload because a kind is still a whole query on its own, and the tests read it that way.
    /// </summary>
    public static string ComposeQuery(string text, SearchKind kind) => ComposeQuery(text, kind, null);

    /// <summary>
    /// The query sent to GitHub: what the user typed, trimmed, then the qualifier a kind needs, then the
    /// qualifiers the reader filled in that this kind can use.
    ///
    /// Two rules hold it together. A query that already names its own kind with a qualifier is left as
    /// typed, because a query with both <c>is:issue</c> and <c>is:pr</c> matches nothing; and a kind's own
    /// qualifier is only added when the reader's words did not already name one. The words may be empty
    /// when a qualifier is there to carry the search, except for code search, which GitHub refuses without
    /// a search term.
    /// </summary>
    public static string ComposeQuery(string text, SearchKind kind, SearchQualifiers? qualifiers)
    {
        var trimmed = (text ?? string.Empty).Trim();
        var filters = qualifiers ?? SearchQualifiers.None;
        var qualifier = filters.ComposeFor(kind);

        if (trimmed.Length == 0 && (SearchQueryRules.NeedsWords(kind) || qualifier.Length == 0))
        {
            throw new ArgumentException("A search needs at least one word.", nameof(text));
        }

        var parts = new List<string>();

        if (trimmed.Length > 0)
        {
            parts.Add(trimmed);
        }

        var kindQualifier = KindQualifier(kind);

        if (kindQualifier is not null && !NamesItsOwnKind(trimmed, kind))
        {
            parts.Add(kindQualifier);
        }

        if (qualifier.Length > 0)
        {
            parts.Add(qualifier);
        }

        return string.Join(' ', parts);
    }

    /// <summary>The qualifier that tells one kind apart inside a shared endpoint, or null when it is alone.</summary>
    private static string? KindQualifier(SearchKind kind) => kind switch
    {
        SearchKind.Issues => IssueQualifier,
        SearchKind.PullRequests => PullRequestQualifier,
        SearchKind.Users => UserQualifier,
        SearchKind.Organizations => OrganizationQualifier,
        _ => null,
    };

    /// <summary>The endpoint a kind is read from, for the documentation and the tests.</summary>
    public static string PathFor(SearchKind kind) => kind switch
    {
        SearchKind.Repositories => RepositoriesPath,
        SearchKind.Issues or SearchKind.PullRequests => IssuesPath,
        SearchKind.Code => CodePath,
        SearchKind.Commits => CommitsPath,
        SearchKind.Users or SearchKind.Organizations => UsersPath,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of search has no endpoint."),
    };

    /// <summary>
    /// True when the query already carries a qualifier that decides which kind of result comes back, for the
    /// endpoint the kind is read from: <c>is:issue</c> and <c>is:pr</c> for the issue endpoint, <c>type:user</c>
    /// and <c>type:org</c> for the account endpoint. A query with both <c>is:issue</c> and <c>is:pr</c> matches
    /// nothing, so the user's own words win over the kind list. A token is compared whole, so a word that
    /// merely contains "is:pr" is not mistaken for it.
    /// </summary>
    private static bool NamesItsOwnKind(string query, SearchKind kind)
    {
        foreach (var token in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var named = kind switch
            {
                SearchKind.Issues or SearchKind.PullRequests =>
                    token.Equals(IssueQualifier, StringComparison.OrdinalIgnoreCase)
                    || token.Equals(PullRequestQualifier, StringComparison.OrdinalIgnoreCase)
                    || token.Equals("type:issue", StringComparison.OrdinalIgnoreCase)
                    || token.Equals("type:pr", StringComparison.OrdinalIgnoreCase),

                SearchKind.Users or SearchKind.Organizations =>
                    token.Equals(UserQualifier, StringComparison.OrdinalIgnoreCase)
                    || token.Equals(OrganizationQualifier, StringComparison.OrdinalIgnoreCase),

                _ => false,
            };

            if (named)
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
    /// One commit. The repository comes from the result's own <c>repository</c> object, which commit search
    /// always sends; a commit GitHub could not attribute to a repository keeps both halves empty and the
    /// row says so instead of inventing one.
    /// </summary>
    private static SearchHit? MapCommit(CommitItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Sha))
        {
            return null;
        }

        var (owner, name) = Split(item.Repository?.FullName, null, null);

        var login = item.Author?.Login;
        var author = string.IsNullOrEmpty(login)
            ? item.Commit?.Author?.Name ?? string.Empty
            : login!;

        var when = item.Commit?.Committer?.Date ?? item.Commit?.Author?.Date;

        return new SearchHit(
            SearchKind.Commits,
            owner,
            name,
            FirstLine(item.Commit?.Message),
            AuthorLogin: author,
            UpdatedAt: when,
            Sha: item.Sha);
    }

    /// <summary>
    /// One account. As with issues and pull requests, the kind comes from the reply rather than from the
    /// kind that was asked for: GitHub says which one an account is in its <c>type</c>, and a row that said
    /// "user" about an organization would be the one mistake this screen cannot make.
    /// </summary>
    private static SearchHit? MapAccount(AccountItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Login))
        {
            return null;
        }

        var kind = string.Equals(item.Type, "Organization", StringComparison.OrdinalIgnoreCase)
            ? SearchKind.Organizations
            : SearchKind.Users;

        return new SearchHit(
            kind,
            string.Empty,
            string.Empty,
            item.Login!,
            AuthorLogin: item.Login);
    }

    /// <summary>The first line of a message, which is what a row shows and what a person calls its title.</summary>
    private static string FirstLine(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return string.Empty;
        }

        var cut = message.IndexOfAny(new[] { '\r', '\n' });

        return cut < 0 ? message : message[..cut];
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

    /// <summary>One commit search result: the hash, the commit itself, the account and the repository.</summary>
    internal sealed class CommitItem
    {
        [JsonPropertyName("sha")]
        public string? Sha { get; set; }

        [JsonPropertyName("commit")]
        public SearchCommitBody? Commit { get; set; }

        [JsonPropertyName("author")]
        public ActorItem? Author { get; set; }

        [JsonPropertyName("repository")]
        public RepositoryRefItem? Repository { get; set; }
    }

    /// <summary>The commit object inside a commit search result: its message, its author and its committer.</summary>
    internal sealed class SearchCommitBody
    {
        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("author")]
        public SearchSignature? Author { get; set; }

        [JsonPropertyName("committer")]
        public SearchSignature? Committer { get; set; }
    }

    /// <summary>A git signature in a commit search result: a name and a date, with no account attached.</summary>
    internal sealed class SearchSignature
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("date")]
        public DateTimeOffset? Date { get; set; }
    }

    /// <summary>One account search result: its login and whether it is a person or an organization.</summary>
    internal sealed class AccountItem
    {
        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }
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
