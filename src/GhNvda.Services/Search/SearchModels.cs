using GhNvda.Contracts.Models;

namespace GhNvda.Services.Search;

/// <summary>
/// What one search field can look for. Each value maps to exactly one GitHub search endpoint, and the
/// two issue kinds share one endpoint with a qualifier: see <see cref="GitHubSearchService"/>.
/// </summary>
public enum SearchKind
{
    /// <summary>Repositories, by name, description or README.</summary>
    Repositories,

    /// <summary>Issues, in every repository the account can see.</summary>
    Issues,

    /// <summary>Pull requests, which GitHub's issue search covers when it is asked for them.</summary>
    PullRequests,

    /// <summary>Files, by their content, at the default branch of the repository they live in.</summary>
    Code,
}

/// <summary>
/// What a caller asks a search service for: the words, which kind, and which page.
/// The words are what the user typed and are never rewritten here; the service adds the qualifier a
/// kind needs, and nothing else.
/// </summary>
public sealed record SearchQuery(string Text, SearchKind Kind, PagedRequest? Page = null)
{
    /// <summary>The page request, defaulting to the first page when the caller left it out.</summary>
    public PagedRequest Request => Page ?? PagedRequest.First;
}

/// <summary>
/// One row of a search result, whatever kind it is. A row carries what it is and where it lives, so a
/// screen can say "issue 12 in octocat/hello-world" instead of a bare title: the kind, the repository
/// it belongs to, and then the field that names it in that repository (a number, a path, or a name).
///
/// <see cref="Owner"/> and <see cref="Name"/> are empty only when GitHub sent a result without a
/// repository it could be attributed to; <see cref="FullName"/> is then empty and the row says so in
/// Arabic rather than inventing a repository.
/// </summary>
public sealed record SearchHit(
    SearchKind Kind,
    string Owner,
    string Name,
    string Title,
    int? Number = null,
    string? Path = null,
    string? AuthorLogin = null,
    bool IsPrivate = false,
    DateTimeOffset? UpdatedAt = null,
    int CommentCount = 0,
    string? DefaultBranch = null,
    string? Description = null)
{
    /// <summary>"owner/name", exactly as GitHub writes it, or empty when the result named no repository.</summary>
    public string FullName => Owner.Length == 0 || Name.Length == 0 ? string.Empty : Owner + "/" + Name;

    /// <summary>True when the row can say which repository it belongs to.</summary>
    public bool HasRepository => FullName.Length > 0;
}

/// <summary>
/// The search the rows on screen came from. Loading another page is allowed only for the same words and
/// the same kind: a page of an older search appended under newer words would put two searches in one
/// list, and a screen-reader user cannot see that the rows stopped belonging together.
/// </summary>
public sealed record ShownSearch(string Text, SearchKind Kind)
{
    /// <summary>True when these words and this kind are the ones the rows belong to.</summary>
    public bool Matches(string text, SearchKind kind) =>
        Kind == kind && string.Equals(Text, text, StringComparison.Ordinal);
}

/// <summary>
/// One page of search results, with the flag that matters for honesty: GitHub answers a query that ran
/// past its time limit with the results it already had and <c>incomplete_results</c> set, so the page
/// carries that fact and the screen says it rather than presenting a partial list as the whole answer.
/// https://docs.github.com/en/rest/search/search?apiVersion=2026-03-10#timeouts-and-incomplete-results
/// </summary>
public sealed record SearchPage(PagedResult<SearchHit> Results, bool Incomplete)
{
    /// <summary>An empty page that claims nothing.</summary>
    public static SearchPage Empty { get; } = new(PagedResult<SearchHit>.Empty, false);

    /// <summary>The rows of this page.</summary>
    public IReadOnlyList<SearchHit> Items => Results.Items;

    /// <summary>The cursor for the next page, or null on the last page.</summary>
    public string? NextCursor => Results.NextCursor;

    /// <summary>The count GitHub reported for the whole search.</summary>
    public int TotalCount => Results.TotalCount;
}
