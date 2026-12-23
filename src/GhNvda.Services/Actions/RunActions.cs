namespace GhNvda.Services.Actions;

/// <summary>
/// Why one of the three run actions is not offered. The screen says the reason in Arabic instead of
/// showing a button that GitHub would refuse: a cancel on a finished run comes back 409, and a re-run of
/// a run that is still going comes back 403, so both are decided here before anything leaves the machine.
/// </summary>
public enum RunActionBlocker
{
    /// <summary>The run has not finished, so it cannot be started again yet.</summary>
    StillRunning,

    /// <summary>The run has finished, so there is nothing left to stop.</summary>
    AlreadyFinished,

    /// <summary>No job of the run failed, so there is no failed job to run again.</summary>
    NothingFailed,
}

/// <summary>
/// What may be done to one run, and why the rest may not. The screen offers the three actions from this
/// and nothing else, so the buttons it shows and the sentences it says can never disagree.
/// </summary>
public sealed record RunActionPlan(
    bool CanReRun,
    bool CanReRunFailed,
    bool CanCancel,
    IReadOnlyList<RunActionBlocker> Blockers);

/// <summary>
/// Decides the three actions of one run from what GitHub reported about it. Pure: no request, no clock,
/// no window, so the rule is tested rather than trusted.
///
/// The rules are GitHub's own. A run can be re-run only once it has finished (GitHub answers 403 to a
/// re-run of a run that is still going), a finished run cannot be cancelled (GitHub answers 409), and
/// "re-run failed jobs" needs at least one job that did not succeed, or it would re-run nothing.
/// </summary>
public static class RunActionPlanner
{
    /// <summary>
    /// The conclusions that count as something to run again. <c>neutral</c> and <c>skipped</c> are left
    /// out on purpose: a job that was skipped was skipped by the workflow's own condition, and running it
    /// again would skip it again.
    /// </summary>
    private static readonly HashSet<string> Unsuccessful = new(StringComparer.OrdinalIgnoreCase)
    {
        "failure",
        "timed_out",
        "startup_failure",
        "cancelled",
        "action_required",
    };

    /// <summary>The three actions for one run.</summary>
    public static RunActionPlan Plan(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var finished = IsFinished(run.Status);
        var failed = AnythingFailed(run);

        var blockers = new List<RunActionBlocker>();

        if (!finished)
        {
            blockers.Add(RunActionBlocker.StillRunning);
        }

        if (finished)
        {
            blockers.Add(RunActionBlocker.AlreadyFinished);
        }

        if (finished && !failed)
        {
            blockers.Add(RunActionBlocker.NothingFailed);
        }

        return new RunActionPlan(
            CanReRun: finished,
            CanReRunFailed: finished && failed,
            CanCancel: !finished,
            Blockers: blockers);
    }

    /// <summary>
    /// True when the run is over. GitHub reports the status as <c>completed</c> for a finished run and a
    /// conclusion beside it; a run that never started carries neither, and is not finished.
    /// </summary>
    public static bool IsFinished(string? status) =>
        string.Equals((status ?? string.Empty).Trim(), "completed", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the run itself or one of its jobs ended in a way that leaves something to run again.
    /// The run's own conclusion is checked too, because the job list is capped at five hundred jobs and a
    /// long run's failed job could sit past that cap.
    /// </summary>
    private static bool AnythingFailed(WorkflowRunDetail run)
    {
        if (run.Conclusion is { } conclusion && Unsuccessful.Contains(conclusion.Trim()))
        {
            return true;
        }

        foreach (var job in run.Jobs)
        {
            if (job.Conclusion is { } jobConclusion && Unsuccessful.Contains(jobConclusion.Trim()))
            {
                return true;
            }
        }

        return false;
    }
}
