using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// The issue surface the shell needs: the issues of one repository, one issue with its comments, and the
/// five writes the issue screens offer.
/// This interface lives in the services layer, not in the frozen contracts: WP3 owns the domain
/// services, and adding it here keeps <c>src/GhNvda.Contracts</c> untouched.
///
/// The reads go through GraphQL and the writes through REST, which is the tree's split: GitHub documents
/// a REST endpoint for every one of these writes, and a write is never retried.
/// Every method here throws <see cref="GitHubException"/> with a classified error, so a screen catches one
/// type and can tell a permission problem from a validation problem without reading a status code.
/// </summary>
public interface IIssueService
{
    /// <summary>
    /// One page of the issues of one repository, filtered and sorted as asked.
    /// A repository this account cannot see fails with <see cref="GitHubErrorKind.NotFound"/>.
    /// </summary>
    Task<PagedResult<IssueSummary>> GetIssuesAsync(string owner, string name, IssueQuery query, CancellationToken ct);

    /// <summary>One issue with its description and comments, or null when it is not visible to this account.</summary>
    Task<IssueDetail?> GetIssueAsync(string owner, string name, int number, CancellationToken ct);

    /// <summary>
    /// The labels and the assignable accounts of one repository, for the new-issue form. A repository
    /// with neither comes back as <see cref="IssueComposerOptions.Empty"/> rather than as a failure.
    /// </summary>
    Task<IssueComposerOptions> GetComposerOptionsAsync(string owner, string name, CancellationToken ct);

    /// <summary>
    /// Creates one issue and returns what GitHub says it created. The draft's title must not be blank;
    /// a blank one is rejected before any request leaves the app.
    /// </summary>
    Task<CreatedIssue> CreateIssueAsync(string owner, string name, NewIssueDraft draft, CancellationToken ct);

    /// <summary>Adds one comment to an issue and returns its id. A blank body is rejected before the request.</summary>
    Task<CreatedComment> AddCommentAsync(string owner, string name, int number, string body, CancellationToken ct);

    /// <summary>
    /// Replaces the body of one comment. GitHub only allows this on a comment the account wrote, and
    /// refuses anything else with <see cref="GitHubErrorKind.Permission"/> or
    /// <see cref="GitHubErrorKind.NotFound"/>; the screen offers the action on the account's own comments.
    /// </summary>
    Task UpdateCommentAsync(string owner, string name, long commentId, string body, CancellationToken ct);

    /// <summary>Opens or closes one issue. Closing needs push or triage access, which GitHub enforces.</summary>
    Task SetIssueStateAsync(string owner, string name, int number, IssueState state, CancellationToken ct);

    /// <summary>
    /// Replaces the title, the description, the labels and the assignees of one issue, and returns what
    /// GitHub says the issue now carries. An empty label list or assignee list removes them all, which is
    /// what the documented update endpoint does with an empty array; a blank title is rejected before any
    /// request leaves the app. Editing needs write access, which GitHub enforces.
    /// https://docs.github.com/en/rest/issues/issues#update-an-issue
    /// </summary>
    Task<UpdatedIssue> UpdateIssueAsync(string owner, string name, int number, IssueEditDraft draft, CancellationToken ct);

    /// <summary>
    /// One page of the sub-issues of one issue. GitHub reports a sub-issue as an issue, so each row is its
    /// number, title, state and address. A repository or a plan without sub-issues answers 404, which the
    /// screen reports as "not available here" instead of as an empty list.
    /// https://docs.github.com/en/rest/issues/sub-issues#list-sub-issues
    /// </summary>
    Task<PagedResult<SubIssueSummary>> GetSubIssuesAsync(string owner, string name, int number, PagedRequest request, CancellationToken ct);

    /// <summary>
    /// Makes one existing issue a sub-issue of another. GitHub's endpoint takes the database id of the
    /// child, not its number, so the number the reader typed is resolved to that id first; a number that
    /// does not exist fails with <see cref="GitHubErrorKind.NotFound"/> before anything is written.
    /// https://docs.github.com/en/rest/issues/sub-issues#add-sub-issue
    /// </summary>
    Task AddSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct);

    /// <summary>
    /// Stops one issue being a sub-issue of another. Both issues stay as they are; only the relation goes.
    /// https://docs.github.com/en/rest/issues/sub-issues#remove-sub-issue
    /// </summary>
    Task RemoveSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct);
}
