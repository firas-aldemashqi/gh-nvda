using GhNvda.Contracts.Models;

namespace GhNvda.Services.Releases;

/// <summary>
/// The releases surface the shell needs: the releases of one repository, its tags, and one release with
/// its files. This interface lives in the services layer, not in the frozen contracts, for the same
/// reason the issue domain does: the contracts carry no release detail type, and adding one here keeps
/// <c>src/GhNvda.Contracts</c> untouched.
/// </summary>
public interface IReleaseService
{
    /// <summary>
    /// One page of the releases of one repository, newest first. A repository this account cannot see
    /// fails with <see cref="GitHubErrorKind.NotFound"/>; a repository with no releases answers with an
    /// empty page, which is a state and not a failure.
    /// </summary>
    Task<PagedResult<ReleaseInfo>> GetReleasesAsync(string owner, string name, PagedRequest request, CancellationToken ct);

    /// <summary>One page of the tags of one repository, newest commit first.</summary>
    Task<PagedResult<TagInfo>> GetTagsAsync(string owner, string name, PagedRequest request, CancellationToken ct);

    /// <summary>
    /// One release, found by its tag, with its files. Null when the tag carries no published release,
    /// which the screen says in Arabic instead of showing an empty release.
    /// </summary>
    Task<ReleaseInfo?> GetReleaseAsync(string owner, string name, string tagName, CancellationToken ct);
}
