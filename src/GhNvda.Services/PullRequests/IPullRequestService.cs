using GhNvda.Contracts.Models;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// The pull-request surface the two screens read: the pull requests of one repository, one of them with
/// its description, its conversation, its commits and its changed files, a review, and a merge.
/// It lives in the services layer, not in the frozen contracts: this work package owns the domain.
/// </summary>
public interface IPullRequestService
{
    /// <summary>
    /// One page of the pull requests of a repository, newest activity first.
    /// A repository this account cannot see fails with <see cref="GitHubErrorKind.NotFound"/>.
    /// </summary>
    Task<PagedResult<PullRequestSummary>> GetPullRequestsAsync(
        string owner,
        string name,
        PullRequestQuery query,
        CancellationToken ct);

    /// <summary>
    /// One pull request with everything the detail screen shows, or null when it is not visible to this
    /// account. The changed files carry GitHub's unified patch, which is what the diff pane reads.
    /// </summary>
    Task<PullRequestDetail?> GetPullRequestAsync(string owner, string name, int number, CancellationToken ct);

    /// <summary>
    /// Submits one review. The body is the reviewer's own words: GitHub requires it for a comment and
    /// accepts an empty one for an approval.
    /// </summary>
    Task<PullRequestReviewResult> SubmitReviewAsync(
        string owner,
        string name,
        int number,
        PullRequestReviewVerdict verdict,
        string body,
        CancellationToken ct);

    /// <summary>
    /// Merges one pull request with the method the caller chose. GitHub refuses a merge that is not
    /// possible, and a refusal is thrown as a classified failure, never returned as a success.
    /// </summary>
    /// <summary>
    /// Opens one pull request from <paramref name="head"/> into <paramref name="baseBranch"/>. A draft is
    /// the default the caller chooses, never a side effect here: the flag is passed explicitly.
    /// </summary>
    Task<CreatedPullRequest?> CreatePullRequestAsync(
        string owner,
        string name,
        string head,
        string baseBranch,
        string title,
        string body,
        bool draft,
        CancellationToken ct);

    Task<PullRequestMergeResult> MergeAsync(
        string owner,
        string name,
        int number,
        PullRequestMergeMethod method,
        CancellationToken ct);
}
