using GhNvda.Contracts.Models;

namespace GhNvda.Services.Wiki;

/// <summary>
/// Reading one page of one repository's wiki.
///
/// Why this is read-only, and why it does not go through the API client: GitHub has no REST or GraphQL
/// endpoint for wikis at all. The wiki is a separate git repository (<c>{owner}/{repo}.wiki.git</c>), and
/// GitHub's own answer on the subject says so plainly: "Wiki content is accessible through a repository's
/// <c>.wiki.git</c> remote, but GitHub's REST and GraphQL APIs do not provide endpoints for reading,
/// searching, or managing wiki pages."
/// https://github.com/github/github-mcp-server/issues/694 (a GitHub maintainer, 6 August 2026)
///
/// So the app reads the one thing GitHub serves over plain HTTPS: the raw file of a page, at
/// <c>https://raw.githubusercontent.com/wiki/{owner}/{repo}/{page}.md</c>. It cannot list the pages, because
/// a listing exists only in the wiki's git tree, and it cannot edit one, because an edit is a git push. The
/// screen says both things in Arabic instead of offering a control that would fail.
///
/// A page this account cannot see answers 404 for a public repository and 404 for a private one the token
/// does not reach, which is why the sentence for it names both cases.
/// </summary>
public interface IWikiService
{
    /// <summary>
    /// Reads one page. <paramref name="pageName"/> is the name as the wiki shows it ("Home", "Getting
    /// started"); the <c>.md</c> suffix and the dash form of a space are added here. A page that does not
    /// exist, or a repository with no wiki, fails with <see cref="GitHubErrorKind.NotFound"/>.
    /// </summary>
    Task<WikiPage> GetPageAsync(string owner, string name, string pageName, CancellationToken ct);
}
