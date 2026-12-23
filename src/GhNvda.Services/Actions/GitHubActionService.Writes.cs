using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Actions;

/// <summary>
/// The writes the Actions screen offers on one run, each on the endpoint GitHub documents, each read from
/// its own page:
///
///   starting a run, <c>POST /repos/{owner}/{repo}/actions/workflows/{workflow_id}/dispatches</c> with a
///   required <c>ref</c> and optional <c>inputs</c>; the workflow file must declare
///   <c>workflow_dispatch</c>, and GitHub answers 200 with the run it started:
///   https://docs.github.com/en/rest/actions/workflows#create-a-workflow-dispatch-event
///
///   running a whole run again, <c>POST /repos/{owner}/{repo}/actions/runs/{run_id}/rerun</c>, 201:
///   https://docs.github.com/en/rest/actions/workflow-runs#re-run-a-workflow
///
///   running only the failed jobs again, <c>POST .../runs/{run_id}/rerun-failed-jobs</c>, 201:
///   https://docs.github.com/en/rest/actions/workflow-runs#re-run-failed-jobs-from-a-workflow-run
///
///   stopping a run that is going, <c>POST .../runs/{run_id}/cancel</c>, 202 Accepted, and 409 when the
///   run has already finished:
///   https://docs.github.com/en/rest/actions/workflow-runs#cancel-a-workflow-run
///
/// The three run actions send no body. None of them is retried: the API client never repeats a write, and
/// a repeated re-run would start the same work twice.
/// </summary>
public sealed partial class GitHubActionService
{
    /// <inheritdoc />
    public Task ReRunAsync(string owner, string name, long runId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runId);

        return _client.SendAsync<object?>(HttpMethod.Post, RunActionPath(owner, name, runId, "rerun"), null, ct);
    }

    /// <inheritdoc />
    public Task ReRunFailedJobsAsync(string owner, string name, long runId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runId);

        return _client.SendAsync<object?>(HttpMethod.Post, RunActionPath(owner, name, runId, "rerun-failed-jobs"), null, ct);
    }

    /// <inheritdoc />
    public Task CancelRunAsync(string owner, string name, long runId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runId);

        // A run that has already finished answers 409 here. The failure travels as the classified error
        // it is, with its status code intact, so the screen can say "the run had already finished" instead
        // of the generic sentence.
        return _client.SendAsync<object?>(HttpMethod.Post, RunActionPath(owner, name, runId, "cancel"), null, ct);
    }

    /// <inheritdoc />
    public async Task<WorkflowDispatchResult?> DispatchWorkflowAsync(
        string owner,
        string name,
        string workflow,
        string branch,
        IReadOnlyDictionary<string, string>? inputs,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(workflow);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        var path = "repos/" + Uri.EscapeDataString(owner)
            + "/" + Uri.EscapeDataString(name)
            + "/actions/workflows/" + Uri.EscapeDataString(workflow)
            + "/dispatches";

        var payload = new DispatchPayload
        {
            Ref = branch,
            Inputs = inputs is { Count: > 0 } ? new Dictionary<string, string>(inputs) : null,
        };

        var reply = await _client.SendAsync<DispatchResponse>(HttpMethod.Post, path, payload, ct).ConfigureAwait(false);

        return reply is null
            ? new WorkflowDispatchResult(null, null, null)
            : new WorkflowDispatchResult(reply.WorkflowRunId, reply.RunUrl, reply.HtmlUrl);
    }

    /// <summary>The address of one of the three actions on a run: rerun, rerun-failed-jobs or cancel.</summary>
    private static string RunActionPath(string owner, string name, long runId, string action) =>
        "repos/" + Uri.EscapeDataString(owner)
        + "/" + Uri.EscapeDataString(name)
        + "/actions/runs/" + runId.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + "/" + action;

    /// <summary>The body the dispatch endpoint takes.</summary>
    internal sealed class DispatchPayload
    {
        [JsonPropertyName("ref")]
        public string Ref { get; set; } = string.Empty;

        [JsonPropertyName("inputs")]
        public Dictionary<string, string>? Inputs { get; set; }
    }

    /// <summary>What the dispatch endpoint answers: the run it started.</summary>
    internal sealed class DispatchResponse
    {
        [JsonPropertyName("workflow_run_id")]
        public long? WorkflowRunId { get; set; }

        [JsonPropertyName("run_url")]
        public string? RunUrl { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }
    }
}
