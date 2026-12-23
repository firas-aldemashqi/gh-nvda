using System.Text;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Actions;

/// <summary>
/// Every Arabic sentence the Actions screens show, built in one place so it can be tested without a
/// window.
///
/// The heart of it is <see cref="State"/>: GitHub reports a run, a job and a step with the same two
/// words, a status and, once it is over, a conclusion. A screen-reader user needs one phrase in words,
/// never the raw token "in_progress", so every value GitHub can send is mapped to one catalog sentence,
/// and a value this app has never seen falls back to a sentence that says the state is unknown instead
/// of printing the token.
///
/// Workflow names, branches, events and commit hashes are GitHub's data: they are isolated, never
/// translated, and never reversed inside an Arabic sentence.
/// </summary>
public static class ActionText
{
    /// <summary>The state of a run, a job or a step as one Arabic phrase.</summary>
    public static string State(string? status, string? conclusion)
    {
        var token = (status ?? string.Empty).Trim().ToLowerInvariant();

        return token switch
        {
            "queued" => Ar.Action.State.Queued,
            "in_progress" => Ar.Action.State.InProgress,
            "waiting" => Ar.Action.State.Waiting,
            "requested" => Ar.Action.State.Requested,
            "pending" => Ar.Action.State.Pending,
            "completed" => Conclusion(conclusion),
            _ => Ar.Action.State.Unknown,
        };
    }

    /// <summary>How a finished run, job or step ended.</summary>
    public static string Conclusion(string? conclusion)
    {
        var token = (conclusion ?? string.Empty).Trim().ToLowerInvariant();

        return token switch
        {
            "success" => Ar.Action.Conclusion.Success,
            "failure" => Ar.Action.Conclusion.Failure,
            "cancelled" => Ar.Action.Conclusion.Cancelled,
            "skipped" => Ar.Action.Conclusion.Skipped,
            "timed_out" => Ar.Action.Conclusion.TimedOut,
            "action_required" => Ar.Action.Conclusion.ActionRequired,
            "neutral" => Ar.Action.Conclusion.Neutral,
            "stale" => Ar.Action.Conclusion.Stale,
            "startup_failure" => Ar.Action.Conclusion.StartupFailure,

            // Finished, with no conclusion GitHub names: the run is over and that is all it said.
            _ => Ar.Action.State.Completed,
        };
    }

    /// <summary>The accessible name of one run row.</summary>
    public static string DescribeRun(WorkflowRunSummary run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Strings.Format(
            Ar.Action.List.Item.A11y,
            Bidi.Isolate(WorkflowName(run.WorkflowName)),
            Bidi.Isolate(NumberText.Format(run.RunNumber)),
            State(run.Status, run.Conclusion),
            Bidi.Isolate(run.HeadBranch),
            Bidi.Isolate(DateText.Format(run.CreatedAt)));
    }

    /// <summary>The accessible name of one job row.</summary>
    public static string DescribeJob(WorkflowJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        return Strings.Format(
            Ar.Action.Run.Job.A11y,
            Bidi.Isolate(JobName(job.Name)),
            State(job.Status, job.Conclusion));
    }

    /// <summary>The accessible name of one step.</summary>
    public static string DescribeStep(WorkflowStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        return Strings.Format(
            Ar.Action.Run.Step.A11y,
            NumberText.Format(step.Number),
            Bidi.Isolate(JobName(step.Name)),
            State(step.Status, step.Conclusion));
    }

    /// <summary>The heading of the run screen: the workflow's own name.</summary>
    public static string RunTitle(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Bidi.Isolate(WorkflowName(run.WorkflowName));
    }

    /// <summary>The line under the heading: which run of that workflow this is.</summary>
    public static string RunNumberLine(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Strings.Format(Ar.Action.Run.Number, Bidi.Isolate(NumberText.Format(run.RunNumber)));
    }

    /// <summary>The metadata block of the run screen: state, branch, event, attempt and both times.</summary>
    public static IReadOnlyList<string> RunMetadataLines(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var lines = new List<string>
        {
            Label(Ar.Action.Run.Title, State(run.Status, run.Conclusion)),
            Label(Ar.Action.Run.Workflow, Bidi.Isolate(WorkflowName(run.WorkflowName))),
            Label(Ar.Action.Run.Branch, Bidi.Isolate(run.HeadBranch)),
            Label(Ar.Action.Run.Event, Bidi.Isolate(run.Event)),
            Strings.Format(Ar.Action.Run.Attempt, Bidi.Isolate(NumberText.Format(run.Attempt))),
            Strings.Format(Ar.Action.Run.Started, Bidi.Isolate(DateText.Format(run.CreatedAt))),
        };

        if (!string.IsNullOrEmpty(run.HeadSha))
        {
            lines.Add(Strings.Format(Ar.Action.Run.Commit, Bidi.Isolate(run.HeadSha)));
        }

        if (run.UpdatedAt is { } updated)
        {
            lines.Add(Strings.Format(Ar.Action.Run.Finished, Bidi.Isolate(DateText.Format(updated))));
        }

        return lines;
    }

    /// <summary>
    /// The steps of one job, one line each, or the sentence that says there is nothing to show. The
    /// steps are read in a pane rather than a list so a job with forty of them stays readable.
    /// </summary>
    public static string StepsText(WorkflowJob? job)
    {
        if (job is null || job.Steps.Count == 0)
        {
            return Ar.Action.Run.Steps.Empty;
        }

        var builder = new StringBuilder();

        foreach (var step in job.Steps)
        {
            if (builder.Length > 0)
            {
                builder.Append(Environment.NewLine);
            }

            builder.Append(DescribeStep(step));
        }

        return builder.ToString();
    }

    /// <summary>The element id the run list restores focus to for one run.</summary>
    public static string FocusId(long runId) => "run:" + NumberText.Format(runId);

    /// <summary>The element id the run screen restores focus to for one job.</summary>
    public static string JobFocusId(long jobId) => "job:" + NumberText.Format(jobId);

    /// <summary>The element id the run screen restores focus to for one artifact.</summary>
    public static string ArtifactFocusId(long artifactId) => "artifact:" + NumberText.Format(artifactId);

    // ---------------------------------------------------------------- the log

    /// <summary>
    /// One log as the pane shows it: GitHub's own lines, each kept in its own order, and one Arabic
    /// sentence at the end when the log was longer than the app reads.
    ///
    /// The isolation per line is what makes a log readable in this app. A log is Latin text inside a
    /// right-to-left window, and without the isolate the bidi algorithm moves the punctuation of every
    /// line to the wrong end. A line that already carries bidi controls is left exactly as it is.
    /// </summary>
    public static string LogText(string? log, bool truncated)
    {
        var builder = new StringBuilder();

        foreach (var raw in (log ?? string.Empty).Split('\n'))
        {
            var line = raw.TrimEnd('\r');

            if (builder.Length > 0)
            {
                builder.Append(Environment.NewLine);
            }

            builder.Append(line.Length == 0 || Bidi.HasControls(line) ? line : Bidi.Isolate(line));
        }

        if (truncated)
        {
            if (builder.Length > 0)
            {
                builder.Append(Environment.NewLine);
            }

            builder.Append(Ar.Action.Log.Truncated);
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>One step as the log scope picker names it: its number, then its name.</summary>
    public static string LogScopeStep(WorkflowStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        return Strings.Format(
            Ar.Action.Log.Scope.Step,
            NumberText.Format(step.Number),
            Bidi.Isolate(JobName(step.Name)));
    }

    /// <summary>The sentence the log pane shows when the chosen scope has nothing to say.</summary>
    public static string LogEmpty() => Ar.Action.Log.Empty;

    /// <summary>A failed log read: the sentence that says the read failed, then what GitHub said.</summary>
    public static string LogFailed(string failureBody) => Strings.Format(Ar.Action.Log.Failed, failureBody);

    // ------------------------------------------------------------ the artifacts

    /// <summary>How many artifacts a run left behind, as a count that reads correctly for every number.</summary>
    public static string ArtifactCount(int count) =>
        Strings.Format(Ar.Action.Artifact.Count, NumberText.Format(count));

    /// <summary>
    /// One artifact as a reader hears it: its name and its size, then either the moment it expires or the
    /// fact that it already has. An expired artifact is still a row, because GitHub still lists it, and the
    /// row says it cannot be downloaded instead of leaving the reader to find out from a failure.
    /// </summary>
    public static string DescribeArtifact(WorkflowArtifact artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact);

        var name = Bidi.Isolate(ArtifactName(artifact.Name));
        var size = Bidi.Isolate(SizeText.Format(artifact.SizeInBytes));

        return artifact.Expired
            ? Strings.Format(Ar.Action.Artifact.A11yExpired, name, size)
            : Strings.Format(Ar.Action.Artifact.A11y, name, size, ExpiryText(artifact.ExpiresAt));
    }

    /// <summary>The sentence that names the artifact a download is bringing.</summary>
    public static string ArtifactDownloadStarted(string artifactName) =>
        Strings.Format(Ar.Progress.Download.Started, Bidi.Isolate(artifactName));

    /// <summary>The line that carries how far an artifact download has come, in bytes and in per cent.</summary>
    public static string ArtifactDownloadProgress(long bytes, long total, int percent) =>
        Strings.Format(
            Ar.Progress.Download.Status,
            Bidi.Isolate(SizeText.Format(bytes)),
            Bidi.Isolate(SizeText.Format(total)),
            NumberText.Format(percent));

    /// <summary>The line a finished artifact download leaves on the screen: what arrived and where it went.</summary>
    public static string ArtifactDownloadFinished(string artifactName, string filePath) =>
        Strings.Format(Ar.Progress.Download.Completed, Bidi.Isolate(artifactName))
        + Environment.NewLine
        + Strings.Format(Ar.Progress.Download.Saved, filePath);

    /// <summary>The line a failed artifact download leaves on the screen: what failed.</summary>
    public static string ArtifactDownloadFailed(string artifactName) =>
        Strings.Format(Ar.A11y.Announce.DownloadFailed, Bidi.Isolate(artifactName));

    /// <summary>The line a cancelled artifact download leaves on the screen.</summary>
    public static string ArtifactDownloadCancelled() => Ar.Progress.Download.Cancelled;

    // -------------------------------------------------------------- the actions

    /// <summary>
    /// What may be done to a run, one sentence per line: what is offered, then why the rest is not. The
    /// screen shows this above its three buttons, so a reader knows before tabbing what to expect and a
    /// button that is missing is explained instead of silently absent.
    /// </summary>
    public static IReadOnlyList<string> ActionStateLines(RunActionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var lines = new List<string>();

        if (plan.CanReRun)
        {
            lines.Add(Ar.Action.Command.CanReRun);
        }

        if (plan.CanReRunFailed)
        {
            lines.Add(Ar.Action.Command.CanReRunFailed);
        }

        if (plan.CanCancel)
        {
            lines.Add(Ar.Action.Command.CanCancel);
        }

        foreach (var blocker in plan.Blockers)
        {
            lines.Add(BlockerLine(blocker));
        }

        return lines;
    }

    /// <summary>Why one action is not offered, in one Arabic sentence.</summary>
    public static string BlockerLine(RunActionBlocker blocker) => blocker switch
    {
        RunActionBlocker.StillRunning => Ar.Action.Blocker.StillRunning,
        RunActionBlocker.AlreadyFinished => Ar.Action.Blocker.AlreadyFinished,
        _ => Ar.Action.Blocker.NothingFailed,
    };

    /// <summary>The question asked before a whole run is started again.</summary>
    public static string ReRunQuestion(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Strings.Format(
            Ar.Action.Confirm.ReRun.Question,
            Bidi.Isolate(NumberText.Format(run.RunNumber)),
            Bidi.Isolate(WorkflowName(run.WorkflowName)),
            Bidi.Isolate(run.HeadBranch));
    }

    /// <summary>The question asked before only the failed jobs are started again.</summary>
    public static string ReRunFailedQuestion(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Strings.Format(
            Ar.Action.Confirm.ReRunFailed.Question,
            Bidi.Isolate(NumberText.Format(run.RunNumber)),
            Bidi.Isolate(WorkflowName(run.WorkflowName)));
    }

    /// <summary>The question asked before GitHub is asked to stop a run.</summary>
    public static string CancelQuestion(WorkflowRunDetail run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Strings.Format(
            Ar.Action.Confirm.Cancel.Question,
            Bidi.Isolate(NumberText.Format(run.RunNumber)),
            Bidi.Isolate(WorkflowName(run.WorkflowName)),
            Bidi.Isolate(run.HeadBranch));
    }

    /// <summary>The line a successful re-run request leaves on the screen.</summary>
    public static string ReRunRequested(int runNumber) =>
        Strings.Format(Ar.Action.ReRun.Requested, Bidi.Isolate(NumberText.Format(runNumber)));

    /// <summary>The line a successful "run the failed jobs again" request leaves on the screen.</summary>
    public static string ReRunFailedRequested(int runNumber) =>
        Strings.Format(Ar.Action.ReRunFailed.Requested, Bidi.Isolate(NumberText.Format(runNumber)));

    /// <summary>The line a successful cancel request leaves on the screen.</summary>
    public static string CancelRequested(int runNumber) =>
        Strings.Format(Ar.Action.Cancel.Requested, Bidi.Isolate(NumberText.Format(runNumber)));

    /// <summary>The sentence for a cancel GitHub refused because the run was already over.</summary>
    public static string CancelRefused() => Ar.Action.Cancel.Refused;

    /// <summary>A failed action on a run: the sentence that says which one failed, then what GitHub said.</summary>
    public static string ActionFailed(string failureBody) =>
        Strings.Format(Ar.Action.Command.Failed, failureBody);

    /// <summary>The sentence the actions block shows when the run has not been read yet.</summary>
    public static string ActionsUnavailable() => Ar.Action.Command.Unavailable;

    private static string WorkflowName(string? name) => string.IsNullOrWhiteSpace(name) ? Ar.Common.Unknown : name!;

    private static string JobName(string? name) => string.IsNullOrWhiteSpace(name) ? Ar.Common.Unknown : name!;

    private static string ArtifactName(string? name) => string.IsNullOrWhiteSpace(name) ? Ar.Common.Unknown : name!;

    private static string ExpiryText(DateTimeOffset? expires) =>
        expires is { } moment ? Bidi.Isolate(DateText.Format(moment)) : Ar.Common.Unknown;

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
