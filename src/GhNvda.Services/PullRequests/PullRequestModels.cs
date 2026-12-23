using GhNvda.Contracts.Models;
using GhNvda.Services.Code;

namespace GhNvda.Services.PullRequests;

/// <summary>Which pull requests the list asks for. The list opens on the open ones, which is the default.</summary>
public enum PullRequestStateFilter
{
    /// <summary>Pull requests still open for review.</summary>
    Open,

    /// <summary>Pull requests closed without being merged, and those that were merged.</summary>
    Closed,

    /// <summary>Every pull request GitHub will report, open and closed.</summary>
    All,
}

/// <summary>
/// What a caller asks the pull-request list for: which states, and which page. GitHub's own order is
/// kept, newest activity first, because that is the order a reader expects on the website.
/// </summary>
public sealed record PullRequestQuery(
    PullRequestStateFilter State = PullRequestStateFilter.Open,
    PagedRequest? Page = null)
{
    /// <summary>The first page of the open pull requests.</summary>
    public static PullRequestQuery First { get; } = new(PullRequestStateFilter.Open, PagedRequest.First);

    /// <summary>The page request, defaulting to the first page when the caller left it out.</summary>
    public PagedRequest Request => Page ?? PagedRequest.First;
}

/// <summary>How GitHub describes the branch relationship of a pull request.</summary>
public enum PullRequestMergeable
{
    /// <summary>Git can merge it as it stands.</summary>
    Mergeable,

    /// <summary>The branches conflict, so git cannot merge it as it stands.</summary>
    Conflicting,

    /// <summary>GitHub has not finished computing the answer yet.</summary>
    Unknown,
}

/// <summary>
/// The merge state GitHub reports for the head branch, in its own vocabulary. Every value is mapped to
/// one Arabic sentence, and a value this app has never seen reads as unknown rather than as a token.
/// </summary>
public enum PullRequestMergeState
{
    /// <summary>Ready to merge, with every requirement satisfied.</summary>
    Clean,

    /// <summary>The head branch is behind the base branch.</summary>
    Behind,

    /// <summary>Blocked by a branch protection rule that is not satisfied.</summary>
    Blocked,

    /// <summary>Conflicts with the base branch.</summary>
    Dirty,

    /// <summary>A draft, which GitHub will not merge.</summary>
    Draft,

    /// <summary>A hook or a check that is not a required status check is pending.</summary>
    HasHooks,

    /// <summary>A non-required check has failed or is pending.</summary>
    Unstable,

    /// <summary>GitHub has not computed the state yet.</summary>
    Unknown,
}

/// <summary>The combined result of the checks GitHub ran for the head commit.</summary>
public enum PullRequestChecks
{
    /// <summary>No check has reported anything for this commit.</summary>
    None,

    /// <summary>Every check passed.</summary>
    Success,

    /// <summary>At least one check failed.</summary>
    Failure,

    /// <summary>A check reported an error rather than a failure.</summary>
    Error,

    /// <summary>Checks are still running.</summary>
    Pending,

    /// <summary>A check is expected but has not started.</summary>
    Expected,

    /// <summary>A state this app has no word for.</summary>
    Unknown,
}

/// <summary>The three merge methods GitHub documents for a pull request.</summary>
public enum PullRequestMergeMethod
{
    /// <summary>A merge commit.</summary>
    Merge,

    /// <summary>One squashed commit.</summary>
    Squash,

    /// <summary>A rebase and a fast-forward.</summary>
    Rebase,
}

/// <summary>What a reviewer can say about a pull request. GitHub's own three review events.</summary>
public enum PullRequestReviewVerdict
{
    /// <summary>Approve the changes.</summary>
    Approve,

    /// <summary>Ask for changes before the pull request can merge.</summary>
    RequestChanges,

    /// <summary>Comment without a verdict.</summary>
    Comment,
}

/// <summary>How a review stands once it has been submitted.</summary>
public enum PullRequestReviewState
{
    /// <summary>The reviewer approved.</summary>
    Approved,

    /// <summary>The reviewer asked for changes.</summary>
    ChangesRequested,

    /// <summary>The reviewer left a comment without a verdict.</summary>
    Commented,

    /// <summary>The review was dismissed.</summary>
    Dismissed,

    /// <summary>The review is still a draft on GitHub.</summary>
    Pending,

    /// <summary>A state this app has no word for.</summary>
    Unknown,
}

/// <summary>One comment in the conversation of a pull request.</summary>
public sealed record PullRequestComment(string AuthorLogin, DateTimeOffset CreatedAt, string Body);

/// <summary>
/// One review of a pull request: who gave it, what it said, when, and its body. A review with no body is
/// normal, which is why the body is not required.
/// </summary>
public sealed record PullRequestReview(
    string AuthorLogin,
    PullRequestReviewState State,
    DateTimeOffset SubmittedAt,
    string Body);

/// <summary>One commit of a pull request, as the commits list shows it.</summary>
public sealed record PullRequestCommit(string Sha, string Message, string AuthorLogin, DateTimeOffset CommittedAt)
{
    /// <summary>The first line of the commit message, which is what a row shows.</summary>
    public string Title
    {
        get
        {
            var cut = Message.IndexOfAny(new[] { '\r', '\n' });
            return cut < 0 ? Message : Message[..cut];
        }
    }
}

/// <summary>
/// One pull request as the detail screen reads it: what it says, who opened it, the two branches, the
/// review decision, the merge state, the checks, the conversation, the commits and the changed files.
///
/// The changed files are the code screens' own <see cref="ChangedFile"/>, with GitHub's unified patch in
/// it, so the detail screen shows a diff through the one diff pane the app already has.
/// </summary>
public sealed record PullRequestDetail(
    string RepositoryFullName,
    int Number,
    string Title,
    string Body,
    PullRequestState State,
    bool IsDraft,
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string HeadBranch,
    string BaseBranch,
    string HeadSha,
    int Additions,
    int Deletions,
    int ChangedFileCount,
    ReviewDecision ReviewDecision,
    PullRequestMergeable Mergeable,
    PullRequestMergeState MergeState,
    PullRequestChecks Checks,
    PullRequestMergeMethod DefaultMergeMethod,
    IReadOnlyList<PullRequestComment> Comments,
    IReadOnlyList<PullRequestReview> Reviews,
    IReadOnlyList<PullRequestCommit> Commits,
    IReadOnlyList<ChangedFile> Files)
{
    /// <summary>True when the pull request is still open, which is the only state that can be merged.</summary>
    public bool IsOpen => State == PullRequestState.Open;

    /// <summary>
    /// The review conversations of this pull request, each with whether it is resolved. Read with the
    /// detail in the same GraphQL request, so a reader who resolves one never has to reload the screen to
    /// see the rest; empty when GitHub reported none.
    /// </summary>
    public IReadOnlyList<PullRequestReviewThread> Threads { get; init; } = Array.Empty<PullRequestReviewThread>();

    /// <summary>
    /// Who GitHub asks for a review right now: accounts and teams. An empty list means nobody was asked,
    /// which the screen says in Arabic rather than leaving a blank line.
    /// </summary>
    public IReadOnlyList<PullRequestReviewer> RequestedReviewers { get; init; } = Array.Empty<PullRequestReviewer>();
}

/// <summary>One review as it was submitted, so the screen can say what happened instead of guessing.</summary>
public sealed record PullRequestReviewResult(PullRequestReviewState State, string AuthorLogin);

/// <summary>What a merge produced: whether GitHub merged it, and the commit it created.</summary>
public sealed record PullRequestMergeResult(bool Merged, string MergeSha);

/// <summary>What opening a pull request produced: its number, its address, and whether it is a draft.</summary>
public sealed record CreatedPullRequest(int Number, string HtmlUrl, bool Draft);
