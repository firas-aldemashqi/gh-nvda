namespace GhNvda.Services.Search;

/// <summary>
/// The one search surface the search screen reads: one query in, one page of rows out, whatever kind it
/// is. It lives in the services layer, not in the frozen contracts, like the issue, code and action
/// domains: this work package owns it, and nothing here changes a shape another package depends on.
/// </summary>
public interface ISearchService
{
    /// <summary>
    /// Runs one search and returns one page. A query with no words is refused with
    /// <see cref="ArgumentException"/>, because GitHub answers an empty query with a validation error
    /// and the screen has a sentence for that state without spending a request.
    /// A failure arrives as <see cref="GhNvda.Contracts.Models.GitHubException"/>, classified like every
    /// other call the app makes.
    /// </summary>
    Task<SearchPage> SearchAsync(SearchQuery query, CancellationToken ct);
}
