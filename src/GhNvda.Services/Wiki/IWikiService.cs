using GhNvda.Contracts.Models;

namespace GhNvda.Services.Wiki;

/// <summary>
/// Reading and writing one repository's wiki, which is a git repository of its own.
///
/// Why there is no API here: GitHub has no REST or GraphQL endpoint for wikis at all. A wiki is a separate
/// git repository at <c>https://github.com/{owner}/{repo}.wiki.git</c>, and GitHub's own answer on the
/// subject says so plainly: "Wiki content is accessible through a repository's <c>.wiki.git</c> remote, but
/// GitHub's REST and GraphQL APIs do not provide endpoints for reading, searching, or managing wiki pages."
/// https://github.com/github/github-mcp-server/issues/694 (a GitHub maintainer, 6 August 2026)
///
/// So every method here is a real git operation against that repository: clone it, change it, push it,
/// and read the result back from the remote. Listing the pages, which no HTTP address can do, is reading
/// the repository's tree.
///
/// The three failures a caller must handle are separate types because they lead to different sentences:
/// <see cref="WikiUnavailableException"/> when there is no wiki to work on, <see cref="WikiPageExistsException"/>
/// when a create would overwrite a page, and <see cref="WikiConflictException"/> when a push was refused
/// because someone else wrote first.
/// </summary>
public interface IWikiService
{
    /// <summary>
    /// Reads the whole page list, and one page's Markdown when a name is given, from one clone so the two
    /// cannot disagree. <paramref name="pageName"/> is the name as the wiki shows it ("Home", "Getting
    /// started"); null reads the list alone.
    /// </summary>
    Task<WikiSnapshot> GetSnapshotAsync(string owner, string name, string? pageName, CancellationToken ct);

    /// <summary>
    /// Creates one page, pushes it, and returns the wiki as GitHub holds it afterwards. Fails with
    /// <see cref="WikiPageExistsException"/> when the name is already taken.
    /// </summary>
    Task<WikiSnapshot> CreatePageAsync(
        string owner,
        string name,
        WikiPageDraft draft,
        WikiAuthor author,
        CancellationToken ct);

    /// <summary>
    /// Replaces one page's Markdown, pushes it, and returns the wiki as GitHub holds it afterwards. Fails
    /// with <see cref="GitHubException"/> kind NotFound when the page is not in the wiki.
    /// </summary>
    Task<WikiSnapshot> UpdatePageAsync(
        string owner,
        string name,
        WikiPageEdit edit,
        WikiAuthor author,
        CancellationToken ct);

    /// <summary>
    /// Deletes one page, pushes the deletion, and returns the wiki as GitHub holds it afterwards. Fails with
    /// <see cref="GitHubException"/> kind NotFound when the page is not in the wiki.
    /// </summary>
    Task<WikiSnapshot> DeletePageAsync(
        string owner,
        string name,
        string pageName,
        WikiAuthor author,
        CancellationToken ct);
}
