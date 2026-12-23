using GhNvda.Contracts.Models;

namespace GhNvda.Services.Releases;

/// <summary>
/// What the release form sends when it creates a release: the tag to cut, the name to give it, the notes
/// to publish with it, and the two flags GitHub keeps separately.
///
/// The draft flag is passed by the caller and never defaulted here, because a draft and a published
/// release are two different promises to the people watching the repository: a published release
/// notifies them, and a draft does not. The pre-release flag is a separate promise again: it says this
/// one is not ready to be the release a reader is told about.
/// </summary>
public sealed record NewReleaseDraft(string TagName, string Name, string Body, bool IsDraft, bool IsPrerelease);

/// <summary>
/// The facts an existing release can be edited for. The tag is deliberately absent: the tag is what
/// people already have in their build scripts and in a link they saved, so the app does not offer to
/// move it. Editing a release changes its name, its notes and the two flags, and nothing else.
/// </summary>
public sealed record ReleaseChanges(string Name, string Body, bool IsDraft, bool IsPrerelease);

/// <summary>
/// The write side of the releases surface: creating a release, editing one, deleting one. It lives in
/// the services layer beside <see cref="IReleaseService"/>, for the same reason that one does: the
/// contracts carry no release shape, and adding one here keeps <c>src/GhNvda.Contracts</c> untouched.
///
/// Every member answers with the release GitHub reports back, not with what was asked for, so a screen
/// announces what exists rather than what it hoped for. A failure is a
/// <see cref="GitHubException"/> carrying the same classified kind every other call uses.
/// </summary>
public interface IReleaseWriteService
{
    /// <summary>
    /// Creates one release. GitHub answers 201 with the release it made, which is returned as the app
    /// reads a release anywhere else. A tag that already carries a release is a
    /// <see cref="GitHubErrorKind.Validation"/> failure from GitHub, not a second release.
    /// </summary>
    Task<ReleaseInfo> CreateAsync(string owner, string name, NewReleaseDraft draft, CancellationToken ct);

    /// <summary>
    /// Edits one release by its numeric id. Turning the draft flag off publishes it, which is why the
    /// screen asks before it sends.
    /// </summary>
    Task<ReleaseInfo> UpdateAsync(string owner, string name, long releaseId, ReleaseChanges changes, CancellationToken ct);

    /// <summary>
    /// Deletes one release by its numeric id. GitHub answers 204 with no body; the tag itself stays in
    /// the repository, which is why the screen says the release went and the tag did not.
    /// </summary>
    Task DeleteAsync(string owner, string name, long releaseId, CancellationToken ct);
}
