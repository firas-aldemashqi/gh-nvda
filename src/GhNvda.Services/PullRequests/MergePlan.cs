using GhNvda.Contracts.Models;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// Why a pull request cannot be merged right now. The values are a closed set, so the screen shows one
/// Arabic sentence per reason and cannot invent a reason the service did not report.
/// </summary>
public enum MergeBlocker
{
    /// <summary>The pull request was already merged.</summary>
    AlreadyMerged,

    /// <summary>The pull request is closed and was not merged.</summary>
    Closed,

    /// <summary>It is a draft, and GitHub does not merge a draft.</summary>
    Draft,

    /// <summary>The branches conflict.</summary>
    Conflicts,

    /// <summary>The head branch is behind the base branch.</summary>
    Behind,

    /// <summary>A check failed or errored.</summary>
    ChecksFailed,

    /// <summary>A check is still running.</summary>
    ChecksPending,

    /// <summary>The branch protection rule requires an approval that is not there yet.</summary>
    ReviewRequired,

    /// <summary>A reviewer asked for changes.</summary>
    ChangesRequested,

    /// <summary>A branch protection rule is not satisfied, and GitHub does not say which.</summary>
    Blocked,

    /// <summary>GitHub has not finished computing whether it can be merged.</summary>
    NotChecked,

    /// <summary>The account is not allowed to merge into this repository.</summary>
    NotAllowed,
}

/// <summary>
/// What choosing merge would do, worked out before the question is asked: which branch into which, with
/// which method, and whether the checks and the review allow it at all.
///
/// This is the one place that decides whether merge is offered, so the screen cannot offer a merge that
/// would fail and the confirmation cannot describe a merge other than the one that will run.
/// </summary>
public sealed record MergePlan(
    bool CanMerge,
    PullRequestMergeMethod Method,
    string HeadBranch,
    string BaseBranch,
    PullRequestChecks Checks,
    PullRequestMergeState State,
    IReadOnlyList<MergeBlocker> Blockers)
{
    /// <summary>The plan for a pull request that may not be merged, used when there is nothing to read.</summary>
    public static MergePlan Refused(MergeBlocker blocker) =>
        new(false, PullRequestMergeMethod.Merge, string.Empty, string.Empty, PullRequestChecks.Unknown, PullRequestMergeState.Unknown, new[] { blocker });
}

/// <summary>
/// Works out whether a pull request can be merged, from what GitHub reported, and nothing else.
///
/// The rule that shapes it: a merge that GitHub would refuse is never offered as if it would work. A
/// conflict, a branch that is behind, a failed check, a draft, a missing approval and a request for
/// changes each become their own reason, so the screen can say which one it is instead of a generic
/// refusal. Only a pull request with no reason against it can be merged.
/// </summary>
public static class MergePlanner
{
    /// <summary>
    /// The plan for one pull request with the merge method the reader chose. The blockers are the same
    /// ones, because a merge method cannot make a refused merge possible: it only decides the shape of the
    /// commit that a possible merge would create.
    /// </summary>
    public static MergePlan PlanFor(PullRequestDetail detail, PullRequestMergeMethod method) =>
        PlanFor(detail) with { Method = method };

    /// <summary>The plan for one pull request. Pure: the same detail always produces the same plan.</summary>
    public static MergePlan PlanFor(PullRequestDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var blockers = new List<MergeBlocker>();

        if (detail.State == PullRequestState.Merged)
        {
            blockers.Add(MergeBlocker.AlreadyMerged);
        }
        else if (detail.State == PullRequestState.Closed)
        {
            blockers.Add(MergeBlocker.Closed);
        }

        if (detail.IsDraft)
        {
            blockers.Add(MergeBlocker.Draft);
        }

        if (detail.Mergeable == PullRequestMergeable.Conflicting || detail.MergeState == PullRequestMergeState.Dirty)
        {
            blockers.Add(MergeBlocker.Conflicts);
        }

        if (detail.MergeState == PullRequestMergeState.Behind)
        {
            blockers.Add(MergeBlocker.Behind);
        }

        switch (detail.Checks)
        {
            case PullRequestChecks.Failure:
            case PullRequestChecks.Error:
                blockers.Add(MergeBlocker.ChecksFailed);
                break;

            case PullRequestChecks.Pending:
            case PullRequestChecks.Expected:
                blockers.Add(MergeBlocker.ChecksPending);
                break;
        }

        switch (detail.ReviewDecision)
        {
            case ReviewDecision.ChangesRequested:
                blockers.Add(MergeBlocker.ChangesRequested);
                break;

            case ReviewDecision.Required:
                blockers.Add(MergeBlocker.ReviewRequired);
                break;
        }

        // A protection rule GitHub does not explain, with no reason already found: say it is blocked
        // rather than pretending the merge would go through.
        if (detail.MergeState == PullRequestMergeState.Blocked && blockers.Count == 0)
        {
            blockers.Add(MergeBlocker.Blocked);
        }

        // GitHub computing the answer is not a refusal, but it is also not a yes: it is not offered.
        if (detail.Mergeable == PullRequestMergeable.Unknown && blockers.Count == 0)
        {
            blockers.Add(MergeBlocker.NotChecked);
        }

        return new MergePlan(
            blockers.Count == 0,
            detail.DefaultMergeMethod,
            detail.HeadBranch,
            detail.BaseBranch,
            detail.Checks,
            detail.MergeState,
            blockers);
    }
}
