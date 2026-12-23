using GhNvda.Contracts.Models;

namespace GhNvda.Services.Discussions;

/// <summary>
/// The discussion surface the shell needs: the categories of one repository, the discussions of one
/// repository filtered by category, one discussion with its thread, and the two writes GitHub allows
/// here, starting a discussion and commenting on one.
///
/// Every method goes through GraphQL, because discussions exist nowhere else: GitHub documents the whole
/// surface as a GraphQL API and has no REST endpoint for it.
/// https://docs.github.com/en/graphql/guides/using-the-graphql-api-for-discussions
///
/// The reads need the <c>repo</c> scope for a private repository and <c>public_repo</c> for a public one;
/// the two writes need <c>write:discussion</c>, which the app already requests. Every method throws
/// <see cref="GitHubException"/> with a classified error, so a screen catches one type.
/// </summary>
public interface IDiscussionService
{
    /// <summary>
    /// The categories of one repository, in the order GitHub returns them. A repository whose owner turned
    /// discussions off answers with an empty list rather than a failure.
    /// </summary>
    Task<IReadOnlyList<DiscussionCategory>> GetCategoriesAsync(string owner, string name, CancellationToken ct);

    /// <summary>
    /// One page of the discussions of one repository, optionally inside one category. A repository this
    /// account cannot see fails with <see cref="GitHubErrorKind.NotFound"/>.
    /// </summary>
    Task<PagedResult<DiscussionSummary>> GetDiscussionsAsync(
        string owner,
        string name,
        DiscussionQuery query,
        CancellationToken ct);

    /// <summary>One discussion with its body and its flattened thread, or null when it is not visible to this account.</summary>
    Task<DiscussionDetail?> GetDiscussionAsync(string owner, string name, int number, CancellationToken ct);

    /// <summary>
    /// Starts one discussion in one category. A draft with no category, no title or no body is rejected
    /// before any request leaves the app, because GitHub rejects all three.
    /// </summary>
    Task<CreatedDiscussion> CreateDiscussionAsync(
        string owner,
        string name,
        NewDiscussionDraft draft,
        CancellationToken ct);

    /// <summary>
    /// Adds one comment to a discussion, as a reply to <paramref name="replyToId"/> when one is given.
    /// <paramref name="discussionId"/> is GitHub's node id for the discussion, not its number, because that
    /// is what the mutation takes. A blank body is rejected before the request.
    /// </summary>
    Task<CreatedDiscussionComment> AddCommentAsync(
        string discussionId,
        string body,
        string? replyToId,
        CancellationToken ct);
}
