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

    private static string WorkflowName(string? name) => string.IsNullOrWhiteSpace(name) ? Ar.Common.Unknown : name!;

    private static string JobName(string? name) => string.IsNullOrWhiteSpace(name) ? Ar.Common.Unknown : name!;

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
