namespace GhNvda.Contracts.Localization;

/// <summary>
/// The pull-request operation ids this pass adds, in their own part of <see cref="LogOperations"/> so the
/// pull-request work owns one file and every other area keeps its own.
///
/// Each of these is a separate failure a reader has to be able to tell apart: a branch list that did not
/// load is not a pull request that was not opened, a line comment that did not send is not a conversation
/// that did not resolve, and a review request that did not go out is not a review that was not submitted.
/// </summary>
public static partial class LogOperations
{
    /// <summary>Reading the branches a pull request can be opened from and into.</summary>
    public const string PullRequestBranches = "pr.branches.load";

    /// <summary>Opening one pull request.</summary>
    public const string PullRequestCreate = "pr.create";

    /// <summary>Adding one comment on one line of a pull request's diff, including a suggestion.</summary>
    public const string PullRequestLineComment = "pr.line.comment";

    /// <summary>Resolving or unresolving one review conversation.</summary>
    public const string PullRequestThread = "pr.thread.resolve";

    /// <summary>Reading who can review a repository, and asking one of them for a review.</summary>
    public const string PullRequestReviewers = "pr.reviewers";
}
