using System.Globalization;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Actions;

/// <summary>
/// The Actions surface over REST, which is where GitHub documents it in full:
///   the runs of a repository, newest first:
///   https://docs.github.com/en/rest/actions/workflow-runs#list-workflow-runs-for-a-repository
///   one run:
///   https://docs.github.com/en/rest/actions/workflow-runs#get-a-workflow-run
///   the jobs of a run, each with its steps:
///   https://docs.github.com/en/rest/actions/workflow-jobs#list-jobs-for-a-workflow-run
///
/// GraphQL was not used here on purpose: the Actions part of the schema does not expose a run's steps,
/// and a screen that shows jobs without their steps is the half of the answer this screen exists for.
///
/// Paging is by page number, because that is what these endpoints take. The next page is only offered
/// while the rows already loaded are fewer than the total GitHub reported, so a last page never turns
/// into an empty request the user has to make to find out it was the last.
/// </summary>
public sealed partial class GitHubActionService : IActionService
{
    /// <summary>The largest page these endpoints serve.</summary>
    private const int MaxPageSize = 100;

    /// <summary>How many job pages one run will read: five hundred jobs, far past any run worth listing.</summary>
    private const int MaxJobPages = 5;

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubActionService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<WorkflowRunSummary>> GetRunsAsync(
        string owner,
        string name,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageOf(request.Cursor);

        var query = new Dictionary<string, string?>
        {
            ["per_page"] = pageSize.ToString(CultureInfo.InvariantCulture),
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
        };

        var response = await _client
            .GetAsync<RunsResponse>(RunsPath(owner, name), query, ct)
            .ConfigureAwait(false);

        var items = new List<WorkflowRunSummary>();

        foreach (var node in response.WorkflowRuns ?? new List<RunNode>())
        {
            if (node.Id == 0)
            {
                continue;
            }

            items.Add(new WorkflowRunSummary(
                node.Id,
                node.Name ?? string.Empty,
                node.RunNumber,
                node.HeadBranch ?? string.Empty,
                node.Event ?? string.Empty,
                node.Status ?? string.Empty,
                node.Conclusion,
                node.CreatedAt,
                node.HeadSha));
        }

        var loaded = (long)page * pageSize;
        var next = loaded < response.TotalCount && items.Count > 0
            ? (page + 1).ToString(CultureInfo.InvariantCulture)
            : null;

        return new PagedResult<WorkflowRunSummary>(items, next, response.TotalCount);
    }

    /// <inheritdoc />
    public async Task<WorkflowRunDetail> GetRunAsync(string owner, string name, long runId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runId);

        var run = await _client
            .GetAsync<RunNode>(RunPath(owner, name, runId), null, ct)
            .ConfigureAwait(false);

        var jobs = await GetJobsAsync(owner, name, runId, ct).ConfigureAwait(false);

        return new WorkflowRunDetail(
            run.Id,
            owner + "/" + name,
            run.Name ?? string.Empty,
            run.RunNumber,
            run.HeadBranch ?? string.Empty,
            run.Event ?? string.Empty,
            run.Status ?? string.Empty,
            run.Conclusion,
            run.HeadSha,
            run.RunAttempt,
            run.CreatedAt,
            run.UpdatedAt,
            jobs);
    }

    /// <inheritdoc />
    public async Task<PagedResult<WorkflowArtifact>> GetArtifactsAsync(
        string owner,
        string name,
        long runId,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runId);
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageOf(request.Cursor);

        var query = new Dictionary<string, string?>
        {
            ["per_page"] = pageSize.ToString(CultureInfo.InvariantCulture),
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
        };

        var response = await _client
            .GetAsync<ArtifactsResponse>(ArtifactsPath(owner, name, runId), query, ct)
            .ConfigureAwait(false);

        var items = new List<WorkflowArtifact>();

        foreach (var node in response.Artifacts ?? new List<ArtifactNode>())
        {
            if (node.Id == 0)
            {
                continue;
            }

            items.Add(new WorkflowArtifact(
                node.Id,
                node.Name ?? string.Empty,
                node.SizeInBytes,
                node.Expired,
                node.CreatedAt,
                node.ExpiresAt,
                node.ArchiveDownloadUrl));
        }

        var loaded = (long)page * pageSize;
        var next = loaded < response.TotalCount && items.Count > 0
            ? (page + 1).ToString(CultureInfo.InvariantCulture)
            : null;

        return new PagedResult<WorkflowArtifact>(items, next, response.TotalCount);
    }

    private async Task<IReadOnlyList<WorkflowJob>> GetJobsAsync(string owner, string name, long runId, CancellationToken ct)
    {
        var jobs = new List<WorkflowJob>();
        var page = 1;
        var total = int.MaxValue;

        while (page <= MaxJobPages && jobs.Count < total)
        {
            var query = new Dictionary<string, string?>
            {
                ["per_page"] = MaxPageSize.ToString(CultureInfo.InvariantCulture),
                ["page"] = page.ToString(CultureInfo.InvariantCulture),
            };

            var response = await _client
                .GetAsync<JobsResponse>(JobsPath(owner, name, runId), query, ct)
                .ConfigureAwait(false);

            total = response.TotalCount;

            var nodes = response.Jobs ?? new List<JobNode>();

            if (nodes.Count == 0)
            {
                break;
            }

            foreach (var node in nodes)
            {
                jobs.Add(new WorkflowJob(
                    node.Id,
                    node.Name ?? string.Empty,
                    node.Status ?? string.Empty,
                    node.Conclusion,
                    node.StartedAt,
                    node.CompletedAt,
                    Steps(node.Steps)));
            }

            page++;
        }

        return jobs;
    }

    private static IReadOnlyList<WorkflowStep> Steps(List<StepNode>? nodes)
    {
        var steps = new List<WorkflowStep>();

        foreach (var node in nodes ?? new List<StepNode>())
        {
            steps.Add(new WorkflowStep(node.Number, node.Name ?? string.Empty, node.Status ?? string.Empty, node.Conclusion));
        }

        return steps;
    }

    /// <summary>The page a cursor names. An absent or unreadable cursor is the first page.</summary>
    private static int PageOf(string? cursor) =>
        int.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;

    private static string RunsPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/actions/runs";

    private static string RunPath(string owner, string name, long runId) =>
        RunsPath(owner, name) + "/" + runId.ToString(CultureInfo.InvariantCulture);

    private static string JobsPath(string owner, string name, long runId) =>
        RunPath(owner, name, runId) + "/jobs";

    private static string ArtifactsPath(string owner, string name, long runId) =>
        RunPath(owner, name, runId) + "/artifacts";

    /// <summary>The runs endpoint: a total and a page of runs.</summary>
    internal sealed class RunsResponse
    {
        [JsonPropertyName("total_count")]
        public int TotalCount { get; set; }

        [JsonPropertyName("workflow_runs")]
        public List<RunNode>? WorkflowRuns { get; set; }
    }

    /// <summary>The jobs endpoint: a total and a page of jobs.</summary>
    internal sealed class JobsResponse
    {
        [JsonPropertyName("total_count")]
        public int TotalCount { get; set; }

        public List<JobNode>? Jobs { get; set; }
    }

    /// <summary>The artifacts endpoint: a total and a page of artifacts.</summary>
    internal sealed class ArtifactsResponse
    {
        [JsonPropertyName("total_count")]
        public int TotalCount { get; set; }

        public List<ArtifactNode>? Artifacts { get; set; }
    }

    /// <summary>One artifact, as the artifacts endpoint reports it.</summary>
    internal sealed class ArtifactNode
    {
        public long Id { get; set; }

        public string? Name { get; set; }

        [JsonPropertyName("size_in_bytes")]
        public long SizeInBytes { get; set; }

        public bool Expired { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset? CreatedAt { get; set; }

        [JsonPropertyName("expires_at")]
        public DateTimeOffset? ExpiresAt { get; set; }

        [JsonPropertyName("archive_download_url")]
        public string? ArchiveDownloadUrl { get; set; }
    }

    /// <summary>One workflow run, as both the list and the run screen read it.</summary>
    internal sealed class RunNode
    {
        public long Id { get; set; }

        public string? Name { get; set; }

        [JsonPropertyName("run_number")]
        public int RunNumber { get; set; }

        [JsonPropertyName("run_attempt")]
        public int RunAttempt { get; set; }

        [JsonPropertyName("head_branch")]
        public string? HeadBranch { get; set; }

        [JsonPropertyName("head_sha")]
        public string? HeadSha { get; set; }

        public string? Event { get; set; }

        public string? Status { get; set; }

        public string? Conclusion { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset CreatedAt { get; set; }

        [JsonPropertyName("updated_at")]
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    /// <summary>One job of a run, with its steps.</summary>
    internal sealed class JobNode
    {
        public long Id { get; set; }

        public string? Name { get; set; }

        public string? Status { get; set; }

        public string? Conclusion { get; set; }

        [JsonPropertyName("started_at")]
        public DateTimeOffset? StartedAt { get; set; }

        [JsonPropertyName("completed_at")]
        public DateTimeOffset? CompletedAt { get; set; }

        public List<StepNode>? Steps { get; set; }
    }

    /// <summary>One step of a job: its number, its name and how it ended.</summary>
    internal sealed class StepNode
    {
        public int Number { get; set; }

        public string? Name { get; set; }

        public string? Status { get; set; }

        public string? Conclusion { get; set; }
    }
}
