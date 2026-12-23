using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Code;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// Every Arabic sentence the pull-request screens show, built in one place so it can be tested without
/// a window and so the list, the detail and the merge confirmation never word the same fact differently.
///
/// The rule that shapes all of it: a branch name, a login, a hash and a pull request title are GitHub's
/// data. They are never translated and never reversed, so each one is wrapped by <see cref="Bidi.Isolate"/>
/// before it enters an Arabic sentence, and the sentence itself is catalog text with no exceptions.
///
/// The diff of a changed file is not built here: a pull request's files are the code screens'
/// <see cref="ChangedFile"/>, and <see cref="CodeText.UnifiedDiff"/> already turns one into the shape the
/// one diff pane reads. A second diff builder would be a second place for a lost line to hide.
/// </summary>
public static partial class PullRequestText
{
    /// <summary>The state of a pull request in one Arabic phrase, with a draft said as a draft.</summary>
    public static string State(PullRequestState state, bool isDraft)
    {
        if (isDraft && state == PullRequestState.Open)
        {
            return Ar.Pr.State.Draft;
        }

        return state switch
        {
            PullRequestState.Open => Ar.Pr.State.Open,
            PullRequestState.Merged => Ar.Pr.State.Merged,
            _ => Ar.Pr.State.Closed,
        };
    }

    /// <summary>The review decision GitHub reports, in one Arabic phrase.</summary>
    public static string ReviewName(ReviewDecision decision) => decision switch
    {
        ReviewDecision.Approved => Ar.Pr.Review.Approved,
        ReviewDecision.Required => Ar.Pr.Review.Required,
        ReviewDecision.ChangesRequested => Ar.Pr.Review.ChangesRequested,
        _ => Ar.Pr.Review.None,
    };

    /// <summary>The merge state GitHub reports, in one Arabic phrase.</summary>
    public static string MergeStateName(PullRequestMergeState state) => state switch
    {
        PullRequestMergeState.Clean => Ar.Pr.MergeState.Clean,
        PullRequestMergeState.Behind => Ar.Pr.MergeState.Behind,
        PullRequestMergeState.Blocked => Ar.Pr.MergeState.Blocked,
        PullRequestMergeState.Dirty => Ar.Pr.MergeState.Dirty,
        PullRequestMergeState.Draft => Ar.Pr.MergeState.Draft,
        PullRequestMergeState.HasHooks => Ar.Pr.MergeState.HasHooks,
        PullRequestMergeState.Unstable => Ar.Pr.MergeState.Unstable,
        _ => Ar.Pr.MergeState.Unknown,
    };

    /// <summary>The combined result of the checks, in one Arabic phrase.</summary>
    public static string ChecksName(PullRequestChecks checks) => checks switch
    {
        PullRequestChecks.Success => Ar.Pr.Check.Success,
        PullRequestChecks.Failure => Ar.Pr.Check.Failure,
        PullRequestChecks.Error => Ar.Pr.Check.Error,
        PullRequestChecks.Pending => Ar.Pr.Check.Pending,
        PullRequestChecks.Expected => Ar.Pr.Check.Expected,
        PullRequestChecks.Unknown => Ar.Pr.Check.Unknown,
        _ => Ar.Pr.Check.None,
    };

    /// <summary>One merge method, in the words the confirmation shows.</summary>
    public static string MethodName(PullRequestMergeMethod method) => method switch
    {
        PullRequestMergeMethod.Squash => Ar.Pr.Method.Squash,
        PullRequestMergeMethod.Rebase => Ar.Pr.Method.Rebase,
        _ => Ar.Pr.Method.Merge,
    };

    /// <summary>The button label of one review verdict.</summary>
    public static string VerdictAction(PullRequestReviewVerdict verdict) => verdict switch
    {
        PullRequestReviewVerdict.Approve => Ar.Pr.Review.Submit.Approve,
        PullRequestReviewVerdict.RequestChanges => Ar.Pr.Review.Submit.RequestChanges,
        _ => Ar.Pr.Review.Submit.Comment,
    };

    /// <summary>The short name of one review verdict, for a confirmation question.</summary>
    public static string VerdictName(PullRequestReviewVerdict verdict) => verdict switch
    {
        PullRequestReviewVerdict.Approve => Ar.Pr.Review.Verdict.Approve,
        PullRequestReviewVerdict.RequestChanges => Ar.Pr.Review.Verdict.RequestChanges,
        _ => Ar.Pr.Review.Verdict.Comment,
    };

    /// <summary>How a submitted review stands, in one Arabic phrase.</summary>
    public static string ReviewStateName(PullRequestReviewState state) => state switch
    {
        PullRequestReviewState.Approved => Ar.Pr.Review.State.Approved,
        PullRequestReviewState.ChangesRequested => Ar.Pr.Review.State.ChangesRequested,
        PullRequestReviewState.Commented => Ar.Pr.Review.State.Commented,
        PullRequestReviewState.Dismissed => Ar.Pr.Review.State.Dismissed,
        PullRequestReviewState.Pending => Ar.Pr.Review.State.Pending,
        _ => Ar.Pr.Review.State.Unknown,
    };

    /// <summary>The accessible name of one pull-request row: number, title, author, review and update time.</summary>
    public static string DescribeRow(PullRequestSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        return Strings.Format(
            Ar.Pr.List.Item.A11y,
            Bidi.Isolate(NumberText.Format(summary.Number)),
            Bidi.Isolate(summary.Title),
            Bidi.Isolate(summary.AuthorLogin),
            ReviewName(summary.Review),
            Bidi.Isolate(DateText.Format(summary.UpdatedAt)));
    }

    /// <summary>The line that names the repository a screen belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Pr.List.Repository, Bidi.Isolate(fullName));

    /// <summary>The heading of the detail screen: the number and the title GitHub gave it.</summary>
    public static string Heading(PullRequestDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        return Strings.Format(
            Ar.Pr.Detail.Heading,
            Bidi.Isolate(NumberText.Format(detail.Number)),
            Bidi.Isolate(detail.Title));
    }

    /// <summary>The two branches, as one phrase: from the head branch into the base branch.</summary>
    public static string BranchPair(string head, string baseBranch) =>
        Strings.Format(Ar.Pr.Detail.Branch.Pair, Bidi.Isolate(head), Bidi.Isolate(baseBranch));

    /// <summary>
    /// The metadata block of the detail screen: state, author, both times, the branches, the review
    /// decision, the checks, the merge state and the line counts. One line per fact, so a reader can
    /// step through them.
    /// </summary>
    public static IReadOnlyList<string> MetadataLines(PullRequestDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        return new List<string>
        {
            Label(Ar.Pr.Detail.State, State(detail.State, detail.IsDraft)),
            Label(Ar.Pr.Detail.Author, Bidi.Isolate(detail.AuthorLogin)),
            Label(Ar.Pr.Detail.Created, Bidi.Isolate(DateText.Format(detail.CreatedAt))),
            Label(Ar.Pr.Detail.Updated, Bidi.Isolate(DateText.Format(detail.UpdatedAt))),
            Label(Ar.Pr.Detail.Branches, BranchPair(detail.HeadBranch, detail.BaseBranch)),
            Label(Ar.Pr.Detail.Review, ReviewName(detail.ReviewDecision)),
            Label(Ar.Pr.Detail.Checks, ChecksName(detail.Checks)),
            Label(Ar.Pr.Detail.MergeState, MergeStateName(detail.MergeState)),
            Label(Ar.Pr.Detail.Added, NumberText.Format(detail.Additions)),
            Label(Ar.Pr.Detail.Removed, NumberText.Format(detail.Deletions)),
            Label(Ar.Pr.Detail.Files.Title, NumberText.Format(detail.ChangedFileCount)),
        };
    }

    /// <summary>The accessible name of one comment in the conversation.</summary>
    public static string DescribeComment(int zeroBasedIndex, PullRequestComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);

        return Strings.Format(
            Ar.Pr.Detail.Conversation.Comment,
            Bidi.Isolate(NumberText.Format(zeroBasedIndex + 1)),
            Bidi.Isolate(comment.AuthorLogin),
            Bidi.Isolate(DateText.Format(comment.CreatedAt)));
    }

    /// <summary>The accessible name of one review in the conversation, with its verdict.</summary>
    public static string DescribeReview(int zeroBasedIndex, PullRequestReview review)
    {
        ArgumentNullException.ThrowIfNull(review);

        return Strings.Format(
            Ar.Pr.Detail.Conversation.Review,
            Bidi.Isolate(NumberText.Format(zeroBasedIndex + 1)),
            Bidi.Isolate(review.AuthorLogin),
            ReviewStateName(review.State),
            Bidi.Isolate(DateText.Format(review.SubmittedAt)));
    }

    /// <summary>The accessible name of one commit of the pull request.</summary>
    public static string DescribeCommit(PullRequestCommit commit)
    {
        ArgumentNullException.ThrowIfNull(commit);

        return Strings.Format(
            Ar.Pr.Detail.Commit.A11y,
            Bidi.Isolate(commit.Sha),
            Bidi.Isolate(commit.Title),
            Bidi.Isolate(commit.AuthorLogin),
            Bidi.Isolate(DateText.Format(commit.CommittedAt)));
    }

    /// <summary>Why a merge is not offered, in one Arabic sentence.</summary>
    public static string BlockerLine(MergeBlocker blocker) => blocker switch
    {
        MergeBlocker.AlreadyMerged => Ar.Pr.Merge.Blocker.AlreadyMerged,
        MergeBlocker.Closed => Ar.Pr.Merge.Blocker.Closed,
        MergeBlocker.Draft => Ar.Pr.Merge.Blocker.Draft,
        MergeBlocker.Conflicts => Ar.Pr.Merge.Blocker.Conflicts,
        MergeBlocker.Behind => Ar.Pr.Merge.Blocker.Behind,
        MergeBlocker.ChecksFailed => Ar.Pr.Merge.Blocker.ChecksFailed,
        MergeBlocker.ChecksPending => Ar.Pr.Merge.Blocker.ChecksPending,
        MergeBlocker.ReviewRequired => Ar.Pr.Merge.Blocker.ReviewRequired,
        MergeBlocker.ChangesRequested => Ar.Pr.Merge.Blocker.ChangesRequested,
        MergeBlocker.NotChecked => Ar.Pr.Merge.Blocker.NotChecked,
        MergeBlocker.NotAllowed => Ar.Pr.Merge.Blocker.NotAllowed,
        _ => Ar.Pr.Merge.Blocker.Blocked,
    };

    /// <summary>
    /// The lines the merge confirmation shows before anything happens: which branch into which, with
    /// which method, and what the checks said. The same plan the call will use, so the question cannot
    /// describe a different merge than the one that runs.
    /// </summary>
    public static IReadOnlyList<string> MergePlanLines(MergePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return new List<string>
        {
            Strings.Format(Ar.Pr.Merge.Plan.Branches, Bidi.Isolate(plan.HeadBranch), Bidi.Isolate(plan.BaseBranch)),
            Strings.Format(Ar.Pr.Merge.Plan.Method, MethodName(plan.Method)),
            Strings.Format(Ar.Pr.Merge.Plan.Checks, ChecksName(plan.Checks)),
        };
    }

    /// <summary>The element id the list restores focus to for one pull request.</summary>
    public static string FocusId(int number) => "pr:" + NumberText.Format(number);

    /// <summary>The element id the detail screen restores focus to for one conversation row.</summary>
    public static string ConversationFocusId(int zeroBasedIndex) => "message:" + NumberText.Format(zeroBasedIndex);

    /// <summary>The element id the detail screen restores focus to for one changed file.</summary>
    public static string FileFocusId(int zeroBasedIndex) => "prfile:" + NumberText.Format(zeroBasedIndex);

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
