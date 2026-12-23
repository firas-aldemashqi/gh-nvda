namespace GhNvda.Services.Actions;

/// <summary>
/// One workflow run as the list shows it: which workflow, which run number, the state in GitHub's own
/// two words (a status and, once it is over, a conclusion), the branch it ran on and when it started.
/// </summary>
public sealed record WorkflowRunSummary(
    long Id,
    string WorkflowName,
    int RunNumber,
    string HeadBranch,
    string Event,
    string Status,
    string? Conclusion,
    DateTimeOffset CreatedAt,
    string? HeadSha);

/// <summary>One step of a job: its number in the job, its name, and how it ended.</summary>
public sealed record WorkflowStep(int Number, string Name, string Status, string? Conclusion);

/// <summary>One job of a run, with the steps GitHub reports for it.</summary>
public sealed record WorkflowJob(
    long Id,
    string Name,
    string Status,
    string? Conclusion,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<WorkflowStep> Steps);

/// <summary>One run with its jobs, which is what the run screen reads.</summary>
public sealed record WorkflowRunDetail(
    long Id,
    string RepositoryFullName,
    string WorkflowName,
    int RunNumber,
    string HeadBranch,
    string Event,
    string Status,
    string? Conclusion,
    string? HeadSha,
    int Attempt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<WorkflowJob> Jobs);

/// <summary>
/// What a workflow dispatch answered. GitHub's dispatch endpoint returns the run it started, so the
/// number is usually there; it is nullable because a response without one must not be read as a failure
/// when the workflow did start.
/// </summary>
public sealed record WorkflowDispatchResult(long? RunId, string? RunUrl, string? HtmlUrl);

/// <summary>
/// One artifact a run left behind: the file GitHub keeps for a while after the run, how big it is, and
/// whether its life has already ended. An expired artifact is still listed, because GitHub still lists
/// it, but it can no longer be downloaded, which is why the flag is carried instead of being worked out
/// from the two dates: GitHub is the one that decides.
/// </summary>
public sealed record WorkflowArtifact(
    long Id,
    string Name,
    long SizeInBytes,
    bool Expired,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? ExpiresAt,
    string? ArchiveDownloadUrl);
