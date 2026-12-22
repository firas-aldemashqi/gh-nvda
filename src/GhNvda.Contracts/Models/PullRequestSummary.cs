namespace GhNvda.Contracts.Models;

/// <summary>
/// One row of the pull-request list.
/// </summary>
public sealed record PullRequestSummary(
    int Number,
    string Title,
    PullRequestState State,
    bool IsDraft,
    string AuthorLogin,
    DateTimeOffset UpdatedAt,
    int CommentCount,
    string HeadBranch,
    string BaseBranch,
    ReviewDecision Review);

/// <summary>A merged pull request is closed on GitHub, but the app must tell them apart.</summary>
public enum PullRequestState
{
    Open,
    Closed,
    Merged,
}

/// <summary>The review decision GitHub reports for a pull request.</summary>
public enum ReviewDecision
{
    None,
    Required,
    Approved,
    ChangesRequested,
}
