using GhNvda.Contracts.Models;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// The pull-request surface the two screens read: the pull requests of one repository, one of them with
/// its description, its conversation, its commits and its changed files, a review, and a merge.
/// It lives in the services layer, not in the frozen contracts: this work package owns the domain.
///
/// The second half of the surface - the branches a pull request is opened from and into, one comment on one
/// line of the diff, the review conversations, and asking for a review - has a default body that reports
/// <see cref="GitHubErrorKind.NotImplemented"/>. That default exists so an implementation written before
/// these five calls existed still compiles and still behaves: a screen that reaches one of them on such an
/// implementation says in Arabic that the feature is not available, instead of the app failing to build or
/// the call silently doing nothing. <see cref="GitHubPullRequestService"/> implements all five.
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
    Task<PullRequestMergeResult> MergeAsync(
        string owner,
        string name,
        int number,
        PullRequestMergeMethod method,
        CancellationToken ct);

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

    /// <summary>
    /// The branches of one repository, with the branch GitHub calls the default. The form opens on that
    /// branch as its base and on the first other branch as its head.
    /// </summary>
    Task<PullRequestBranchList> GetBranchesAsync(string owner, string name, CancellationToken ct) =>
        throw NotImplemented(nameof(GetBranchesAsync));

    /// <summary>
    /// Adds one comment on one line of the diff, or one suggestion when the body carries GitHub's own
    /// suggestion block. GitHub anchors the comment to <see cref="PullRequestLineCommentDraft.CommitSha"/>.
    /// </summary>
    Task<PullRequestLineComment> AddLineCommentAsync(
        string owner,
        string name,
        int number,
        PullRequestLineCommentDraft comment,
        CancellationToken ct) =>
        throw NotImplemented(nameof(AddLineCommentAsync));

    /// <summary>Resolves or unresolves one review conversation, and answers its new state.</summary>
    Task<PullRequestThreadState> SetThreadResolvedAsync(
        string owner,
        string name,
        int number,
        string threadId,
        bool resolved,
        CancellationToken ct) =>
        throw NotImplemented(nameof(SetThreadResolvedAsync));

    /// <summary>Who can be asked for a review in this repository: its collaborators, and its teams.</summary>
    Task<PullRequestReviewerCandidates> GetReviewerCandidatesAsync(string owner, string name, CancellationToken ct) =>
        throw NotImplemented(nameof(GetReviewerCandidatesAsync));

    /// <summary>Asks one or more accounts and teams for a review, and answers who the request now names.</summary>
    Task<IReadOnlyList<PullRequestReviewer>> RequestReviewersAsync(
        string owner,
        string name,
        int number,
        IReadOnlyList<string> users,
        IReadOnlyList<string> teams,
        CancellationToken ct) =>
        throw NotImplemented(nameof(RequestReviewersAsync));

    /// <summary>The failure an implementation without this call reports, in the app's own classified shape.</summary>
    private static GitHubException NotImplemented(string operation) =>
        new(GitHubError.Create(
            GitHubErrorKind.NotImplemented,
            operation,
            "This pull-request implementation does not carry this call."));
}
