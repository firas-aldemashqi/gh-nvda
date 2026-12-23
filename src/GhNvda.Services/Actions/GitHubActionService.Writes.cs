using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Actions;

/// <summary>
/// Starting a run, through the endpoint GitHub documents at
/// https://docs.github.com/en/rest/actions/workflows#create-a-workflow-dispatch-event:
/// <c>POST /repos/{owner}/{repo}/actions/workflows/{workflow_id}/dispatches</c> with a required
/// <c>ref</c> and optional <c>inputs</c>. The workflow file must declare <c>workflow_dispatch</c>, and
/// GitHub answers 200 with the run it started, so the screen can name that run instead of guessing.
/// </summary>
public sealed partial class GitHubActionService
{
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
