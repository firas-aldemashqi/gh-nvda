using GhNvda.Contracts.Models;

namespace GhNvda.Services.Actions;

/// <summary>
/// The Actions surface the two Actions screens read and write: the runs of one repository, one page at a
/// time, one run with its jobs and their steps, the artifacts that run left behind, and the three actions
/// GitHub allows on a run (run it again, run its failed jobs again, stop it).
/// It lives in the services layer, not in the frozen contracts: this work package owns the domain.
///
/// Reading a log and bringing an artifact down are not here: both leave the JSON API for a redirect to a
/// storage host, so they belong to <see cref="IActionDownloader"/>, which is handed the token the same way
/// the release downloader is.
/// </summary>
public interface IActionService
{
    /// <summary>
    /// One page of the workflow runs of a repository, newest first. A repository this account cannot see
    /// fails with <see cref="GitHubErrorKind.NotFound"/>.
    /// </summary>
    Task<PagedResult<WorkflowRunSummary>> GetRunsAsync(string owner, string name, PagedRequest request, CancellationToken ct);

    /// <summary>One run with its jobs and steps. A run this account cannot see fails with NotFound.</summary>
    Task<WorkflowRunDetail> GetRunAsync(string owner, string name, long runId, CancellationToken ct);

    /// <summary>
    /// One page of the artifacts one run left behind. GitHub keeps them for a while and then expires
    /// them; an expired artifact is still a row, and the row says so.
    /// </summary>
    Task<PagedResult<WorkflowArtifact>> GetArtifactsAsync(
        string owner,
        string name,
        long runId,
        PagedRequest request,
        CancellationToken ct);

    /// <summary>
    /// Asks GitHub to run a whole run again. GitHub answers 201 with an empty body and starts a new
    /// attempt; a run that has not finished fails with <see cref="GitHubErrorKind.Permission"/>.
    /// </summary>
    Task ReRunAsync(string owner, string name, long runId, CancellationToken ct);

    /// <summary>
    /// Asks GitHub to run the failed jobs of a run again, with the jobs that depend on them. GitHub
    /// answers 201 with an empty body.
    /// </summary>
    Task ReRunFailedJobsAsync(string owner, string name, long runId, CancellationToken ct);

    /// <summary>
    /// Asks GitHub to stop a run that is still going. GitHub answers 202 Accepted, which means the
    /// request was taken and the run stops shortly; a run that has already finished fails with a 409
    /// status on the error, which the screen reports as its own sentence.
    /// </summary>
    Task CancelRunAsync(string owner, string name, long runId, CancellationToken ct);

    /// <summary>
    /// Starts one workflow run on a branch, through the dispatch endpoint. <paramref name="workflow"/> is
    /// the workflow's file name or its id. Inputs are the ones the workflow file declares; pass null for
    /// its defaults. Returns what GitHub said it started.
    /// </summary>
    Task<WorkflowDispatchResult?> DispatchWorkflowAsync(
        string owner,
        string name,
        string workflow,
        string branch,
        IReadOnlyDictionary<string, string>? inputs,
        CancellationToken ct);
}
