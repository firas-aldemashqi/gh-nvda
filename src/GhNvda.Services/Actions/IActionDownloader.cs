using GhNvda.Contracts.Models;

namespace GhNvda.Services.Actions;

/// <summary>
/// One log to read: the log of a whole job, or the log of one step of it. <paramref name="StepNumber"/>
/// is the step's own <c>number</c> from the job's steps, which is the number the step is shown with, and
/// null means the whole job.
/// </summary>
public sealed record ActionLogRequest(string Owner, string Repository, long JobId, int? StepNumber);

/// <summary>
/// What one log read produced: the text, whether GitHub sent more than the app reads, and how many bytes
/// were taken. <paramref name="Truncated"/> is a fact the screen says out loud, because a reader who
/// cannot see the end of a file cannot tell that it stops early.
/// </summary>
public sealed record ActionLogResult(string Text, bool Truncated, long BytesRead);

/// <summary>One artifact to bring down: which repository it belongs to, and the artifact itself.</summary>
public sealed record ActionArtifactRequest(string Owner, string Repository, WorkflowArtifact Artifact);

/// <summary>Where a finished artifact download went and how many bytes were written.</summary>
public sealed record ActionFileResult(string FilePath, long BytesWritten);

/// <summary>
/// The two Actions reads that leave the JSON API. Each of the three endpoints answers 302 with a
/// <c>Location</c> pointing at a storage host, on an address that expires in a minute, so none of them
/// can go through the JSON client: two return plain text and the third returns a zip.
///
///   the log of a job, <c>GET /repos/{owner}/{repo}/actions/jobs/{job_id}/logs</c>:
///   https://docs.github.com/en/rest/actions/workflow-jobs#download-job-logs-for-a-workflow-run
///   the log of one step, <c>GET /repos/{owner}/{repo}/actions/jobs/{job_id}/steps/{step_number}/logs</c>:
///   https://docs.github.com/en/rest/actions/workflow-jobs#download-step-logs-for-a-workflow-run-job
///   one artifact, <c>GET /repos/{owner}/{repo}/actions/artifacts/{artifact_id}/zip</c>:
///   https://docs.github.com/en/rest/actions/artifacts#download-an-artifact
/// </summary>
public interface IActionDownloader
{
    /// <summary>
    /// Reads one log as text. A log longer than the reader's own limit is cut there and reported as
    /// truncated, instead of being read whole into a window. A failure is a
    /// <see cref="GitHubException"/> with the kind the API layer uses; a cancellation by the caller is an
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<ActionLogResult> ReadLogAsync(ActionLogRequest request, CancellationToken ct);

    /// <summary>
    /// Brings one artifact down and returns where it landed. <paramref name="progress"/> receives the
    /// number of bytes written so far, so a screen can carry a bar a reader can follow.
    /// </summary>
    Task<ActionFileResult> DownloadArtifactAsync(
        ActionArtifactRequest request,
        IProgress<long>? progress,
        CancellationToken ct);
}
