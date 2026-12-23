using GhNvda.Contracts.Models;

namespace GhNvda.Services.Search;

/// <summary>
/// What one search field can look for. Each value maps to exactly one GitHub search endpoint, and the
/// two issue kinds, the two account kinds and the pull requests share one with a qualifier: see
/// <see cref="GitHubSearchService"/>.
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

    /// <summary>Commits, by their message, across the repositories the account can see.</summary>
    Commits,

    /// <summary>Personal accounts, by their login, their name or the language of their repositories.</summary>
    Users,

    /// <summary>Organizations, which GitHub's account search answers when it is asked for them.</summary>
    Organizations,
}

/// <summary>
/// One of the seven qualifiers the search screen can add to a query. Each one is a documented GitHub
/// search qualifier, and each one applies to some of the kinds and not to others:
///   repositories: https://docs.github.com/en/search-github/searching-on-github/searching-for-repositories
///   issues and pull requests: https://docs.github.com/en/search-github/searching-on-github/searching-issues-and-pull-requests
///   code: https://docs.github.com/en/search-github/searching-on-github/searching-code
///   commits: https://docs.github.com/en/search-github/searching-on-github/searching-commits
///   accounts, users and organizations alike: https://docs.github.com/en/search-github/searching-on-github/searching-users
/// </summary>
public enum SearchQualifier
{
    /// <summary><c>repo:owner/name</c>: one repository, and everything inside it.</summary>
    Repository,

    /// <summary><c>user:login</c>: the repositories a personal account owns, or that account itself.</summary>
    User,

    /// <summary><c>org:login</c>: the repositories an organization owns, or that organization itself.</summary>
    Organization,

    /// <summary><c>language:name</c>: the language GitHub records for a repository.</summary>
    Language,

    /// <summary><c>state:open</c> or <c>state:closed</c>: an issue's or a pull request's state.</summary>
    State,

    /// <summary><c>author:login</c>: who wrote the issue, the pull request or the commit.</summary>
    Author,

    /// <summary><c>label:name</c>: a label an issue or a pull request carries.</summary>
    Label,
}

/// <summary>
/// The qualifiers the reader filled in, exactly as they typed them. Nothing here is validated against
/// GitHub's own vocabulary: a wrong label name is GitHub's answer to give, and inventing a list of
/// allowed values here would refuse a search GitHub would have run.
///
/// The one rule this type owns is which qualifier applies to which kind. A qualifier that does not apply
/// is never quietly added to the query, because GitHub answers an unsupported qualifier with a short or
/// empty list and the reader would read that as "nothing matched" instead of "that is not a thing here".
/// </summary>
public sealed record SearchQualifiers(
    string? Repository = null,
    string? User = null,
    string? Organization = null,
    string? Language = null,
    string? State = null,
    string? Author = null,
    string? Label = null)
{
    /// <summary>No qualifier at all, which is what the top bar's field starts from.</summary>
    public static SearchQualifiers None { get; } = new();

    /// <summary>True when the reader left every field empty.</summary>
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Repository)
        && string.IsNullOrWhiteSpace(User)
        && string.IsNullOrWhiteSpace(Organization)
        && string.IsNullOrWhiteSpace(Language)
        && string.IsNullOrWhiteSpace(State)
        && string.IsNullOrWhiteSpace(Author)
        && string.IsNullOrWhiteSpace(Label);

    /// <summary>The value the reader typed for one qualifier, trimmed, or an empty string.</summary>
    public string ValueOf(SearchQualifier qualifier) => (qualifier switch
    {
        SearchQualifier.Repository => Repository,
        SearchQualifier.User => User,
        SearchQualifier.Organization => Organization,
        SearchQualifier.Language => Language,
        SearchQualifier.State => State,
        SearchQualifier.Author => Author,
        _ => Label,
    })?.Trim() ?? string.Empty;

    /// <summary>
    /// Whether a qualifier means anything for one kind of search. The table is GitHub's, read from the
    /// five pages above; a kind that does not appear beside a qualifier is a kind where GitHub documents
    /// no such filter.
    /// </summary>
    public static bool AppliesTo(SearchKind kind, SearchQualifier qualifier) => qualifier switch
    {
        SearchQualifier.Repository =>
            kind is SearchKind.Issues or SearchKind.PullRequests or SearchKind.Code or SearchKind.Commits,

        // Every kind takes a user or an organization: they narrow the repositories a search looks in, and
        // for the account kinds they name the account itself.
        SearchQualifier.User => true,

        SearchQualifier.Organization => true,

        SearchQualifier.Language =>
            kind is SearchKind.Repositories or SearchKind.Issues or SearchKind.PullRequests
                or SearchKind.Code or SearchKind.Users or SearchKind.Organizations,

        SearchQualifier.State => kind is SearchKind.Issues or SearchKind.PullRequests,

        SearchQualifier.Author => kind is SearchKind.Issues or SearchKind.PullRequests or SearchKind.Commits,

        _ => kind is SearchKind.Issues or SearchKind.PullRequests,
    };

    /// <summary>
    /// The qualifiers the reader filled in that this kind cannot use, in reading order. The screen says
    /// which ones it left out, so a search that ignored something never reads as a search that used it.
    /// </summary>
    public IReadOnlyList<SearchQualifier> IgnoredBy(SearchKind kind)
    {
        var ignored = new List<SearchQualifier>();

        foreach (var qualifier in All)
        {
            if (ValueOf(qualifier).Length > 0 && !AppliesTo(kind, qualifier))
            {
                ignored.Add(qualifier);
            }
        }

        return ignored;
    }

    /// <summary>The qualifiers in the order the screen shows them, which is also the order they are sent.</summary>
    public static IReadOnlyList<SearchQualifier> All { get; } = new[]
    {
        SearchQualifier.Repository,
        SearchQualifier.User,
        SearchQualifier.Organization,
        SearchQualifier.Language,
        SearchQualifier.State,
        SearchQualifier.Author,
        SearchQualifier.Label,
    };

    /// <summary>
    /// The qualifier tokens this kind can use, ready to append to the words: <c>repo:octocat/hello-world</c>,
    /// <c>label:"help wanted"</c>. A value with a space or a quote is quoted, because that is how GitHub's
    /// search syntax carries a multi-word value.
    /// </summary>
    public string ComposeFor(SearchKind kind)
    {
        var tokens = new List<string>();

        foreach (var qualifier in All)
        {
            var value = ValueOf(qualifier);

            if (value.Length == 0 || !AppliesTo(kind, qualifier))
            {
                continue;
            }

            tokens.Add(Token(qualifier, value, kind));
        }

        return string.Join(' ', tokens);
    }

    /// <summary>
    /// One qualifier as GitHub's syntax writes it. The pull request kind is the one place a value is
    /// rewritten: GitHub spells a merged pull request <c>is:merged</c>, and <c>state:merged</c> would match
    /// nothing at all.
    /// </summary>
    private static string Token(SearchQualifier qualifier, string value, SearchKind kind)
    {
        if (kind == SearchKind.PullRequests
            && qualifier == SearchQualifier.State
            && string.Equals(value, "merged", StringComparison.OrdinalIgnoreCase))
        {
            return "is:merged";
        }

        var name = qualifier switch
        {
            SearchQualifier.Repository => "repo",
            SearchQualifier.User => "user",
            SearchQualifier.Organization => "org",
            SearchQualifier.Language => "language",
            SearchQualifier.State => "state",
            SearchQualifier.Author => "author",
            _ => "label",
        };

        return name + ":" + Quote(value);
    }

    /// <summary>
    /// A value as the query carries it: quoted when it holds a space or a quote, with any quote of its own
    /// removed first, because GitHub's search syntax has no escape for one inside a quoted value.
    /// </summary>
    private static string Quote(string value) =>
        value.Contains(' ', StringComparison.Ordinal) || value.Contains('"', StringComparison.Ordinal)
            ? "\"" + value.Replace("\"", string.Empty, StringComparison.Ordinal) + "\""
            : value;
}

/// <summary>
/// What a caller asks a search service for: the words, which kind, which qualifiers, and which page.
/// The words are what the user typed and are never rewritten here; the service adds the qualifier a
/// kind needs and the qualifiers the reader filled in, and nothing else.
/// </summary>
public sealed record SearchQuery(
    string Text,
    SearchKind Kind,
    PagedRequest? Page = null,
    SearchQualifiers? Qualifiers = null)
{
    /// <summary>The page request, defaulting to the first page when the caller left it out.</summary>
    public PagedRequest Request => Page ?? PagedRequest.First;

    /// <summary>The qualifiers, defaulting to none when the caller left them out.</summary>
    public SearchQualifiers Filters => Qualifiers ?? SearchQualifiers.None;
}

/// <summary>
/// The two rules that decide whether a search can run at all, in one place so the screen and the service
/// cannot disagree about it: GitHub's code search needs a search term even when a qualifier narrows it,
/// and every other kind runs on a qualifier alone.
/// https://docs.github.com/en/search-github/searching-on-github/searching-code
/// </summary>
public static class SearchQueryRules
{
    /// <summary>True when this kind needs words and cannot run on qualifiers alone.</summary>
    public static bool NeedsWords(SearchKind kind) => kind == SearchKind.Code;

    /// <summary>True when this search has something to send: words, or a qualifier the kind can use.</summary>
    public static bool CanRun(string? text, SearchKind kind, SearchQualifiers? qualifiers)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (NeedsWords(kind))
        {
            return false;
        }

        return qualifiers is not null && qualifiers.ComposeFor(kind).Length > 0;
    }
}

/// <summary>
/// One row of a search result, whatever kind it is. A row carries what it is and where it lives, so a
/// screen can say "issue 12 in octocat/hello-world" instead of a bare title: the kind, the repository
/// it belongs to, and then the field that names it in that repository (a number, a path, a hash or a name).
///
/// <see cref="Owner"/> and <see cref="Name"/> are empty only when GitHub sent a result without a
/// repository it could be attributed to, or when the result is an account rather than a repository's
/// content; <see cref="FullName"/> is then empty and the row says so in Arabic rather than inventing a
/// repository.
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
    string? Description = null,
    string? Sha = null)
{
    /// <summary>"owner/name", exactly as GitHub writes it, or empty when the result named no repository.</summary>
    public string FullName => Owner.Length == 0 || Name.Length == 0 ? string.Empty : Owner + "/" + Name;

    /// <summary>True when the row can say which repository it belongs to.</summary>
    public bool HasRepository => FullName.Length > 0;

    /// <summary>True when the row names an account rather than something inside a repository.</summary>
    public bool IsAccount => Kind is SearchKind.Users or SearchKind.Organizations;
}

/// <summary>
/// The search the rows on screen came from. Loading another page is allowed only for the same words, the
/// same kind and the same qualifiers: a page of an older search appended under newer words would put two
/// searches in one list, and a screen-reader user cannot see that the rows stopped belonging together.
/// </summary>
public sealed record ShownSearch(string Text, SearchKind Kind, string QualifierKey = "")
{
    /// <summary>True when these words, this kind and these qualifiers are the ones the rows belong to.</summary>
    public bool Matches(string text, SearchKind kind, string qualifierKey = "") =>
        Kind == kind
        && string.Equals(Text, text, StringComparison.Ordinal)
        && string.Equals(QualifierKey, qualifierKey, StringComparison.Ordinal);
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
