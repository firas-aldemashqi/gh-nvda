using GhNvda.Contracts.Models;

namespace GhNvda.Services.Gists;

/// <summary>
/// The gist surface: the signed-in account's gists, one gist with its files, creating one, and editing one.
///
/// Gists are the one part of this app that is not about a repository: they belong to the account, which is
/// why the screen is a sidebar section of its own rather than something inside a repository. Every call here
/// needs the <c>gist</c> scope, which the app already requests.
/// https://docs.github.com/en/rest/gists/gists
///
/// The list endpoint reports a file's name, size and address but not its text, so a row never claims to hold
/// content it did not read. The text arrives with the one-gist endpoint, and a file GitHub truncated says so.
/// </summary>
public interface IGistService
{
    /// <summary>One page of the signed-in account's gists, most recently updated first, which is GitHub's own order.</summary>
    Task<PagedResult<GistSummary>> GetGistsAsync(PagedRequest request, CancellationToken ct);

    /// <summary>One gist with its files and their text. A gist this account cannot see fails with NotFound.</summary>
    Task<GistDetail> GetGistAsync(string gistId, CancellationToken ct);

    /// <summary>Creates one gist with one file, and returns what GitHub says it created.</summary>
    Task<GistDetail> CreateGistAsync(GistDraft draft, CancellationToken ct);

    /// <summary>
    /// Changes the description, or one file's text, or both, and returns the gist as GitHub reports it after
    /// the change. Nothing the edit does not name is sent.
    /// </summary>
    Task<GistDetail> UpdateGistAsync(GistEdit edit, CancellationToken ct);
}
