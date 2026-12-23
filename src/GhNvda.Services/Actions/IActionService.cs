using GhNvda.Contracts.Models;

namespace GhNvda.Services.Actions;

/// <summary>
/// The Actions surface the two Actions screens read: the runs of one repository, one page at a time, and
/// one run with its jobs and their steps.
/// It lives in the services layer, not in the frozen contracts: this work package owns the domain.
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
