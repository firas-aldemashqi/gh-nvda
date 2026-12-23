using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Actions;
using GhNvda.Services.Code;
using GhNvda.Services.Issues;
using GhNvda.Services.PullRequests;

namespace GhNvda.Services.Assistant;

/// <summary>What one tool call produced: whether it ran, the sentence for it, and any text it returned.</summary>
public sealed record AgentToolResult(bool Ran, string Sentence, string? Text = null);

/// <summary>
/// Runs the assistant's GitHub actions. Every call passes <see cref="AgentGate"/> first, so a permission
/// the user did not grant stops it before anything is read or written; then it is logged with what it
/// did, so a wrong action can be read back afterwards; then it is carried out with the app's own services
/// and the app's own token, never with the model's credentials.
///
/// All eight declared actions are carried here: reading a file, writing a file and committing it to a
/// branch, creating a branch, opening a pull request, commenting on an issue or a pull request, reading a
/// workflow run, triggering a workflow run, and merging a pull request. Each one is a separate grant, and
/// each sentence names what changes in the user's terms.
/// </summary>
public sealed class AgentToolRunner
{
    private readonly ICodeService _code;
    private readonly ICodeEditService _edits;
    private readonly IIssueService _issues;
    private readonly IPullRequestService _pullRequests;
    private readonly IActionService _actions;
    private readonly IAppLogger _logger;
    private readonly Func<AgentPermissions> _permissions;

    /// <summary>Creates the runner over the services it may use and the grants it must respect.</summary>
    public AgentToolRunner(
        ICodeService code,
        ICodeEditService edits,
        IIssueService issues,
        IPullRequestService pullRequests,
        IActionService actions,
        IAppLogger logger,
        Func<AgentPermissions> permissions)
    {
        _code = code;
        _edits = edits;
        _issues = issues;
        _pullRequests = pullRequests;
        _actions = actions;
        _logger = logger;
        _permissions = permissions;
    }

    /// <summary>
    /// True when this build can carry the action out at all. Every declared action is carried now: the
    /// three that were missing - creating a branch, opening a pull request and triggering a workflow -
    /// are wired to the git refs, pull request and workflow dispatch endpoints.
    /// </summary>
    public static bool Supports(AgentToolKind tool) => tool is AgentToolKind.ReadFile
        or AgentToolKind.WriteFile
        or AgentToolKind.CreateBranch
        or AgentToolKind.OpenPullRequest
        or AgentToolKind.Comment
        or AgentToolKind.ReadRun
        or AgentToolKind.TriggerWorkflow
        or AgentToolKind.MergePullRequest;

    /// <summary>The one sentence that says what the assistant can do right now.</summary>
    public static string Availability => Ar.Agent.Tool.CanDo;

    /// <summary>Judges and, when allowed, carries out one call.</summary>
    public async Task<AgentToolResult> RunAsync(AgentToolCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        var decision = AgentGate.Decide(_permissions(), call);

        if (!decision.Runs)
        {
            _logger.Warning(AssistantOperations.Chat, LogMessages.AssistantFailed, "tool:" + call.Tool + ":refused");
            return new AgentToolResult(false, decision.Sentence);
        }

        if (!Supports(call.Tool))
        {
            var sentence = Strings.Format(Ar.Agent.Tool.NotAvailable, Bidi.Isolate(call.Tool.ToString()), Availability);
            _logger.Warning(AssistantOperations.Chat, LogMessages.AssistantFailed, "tool:" + call.Tool + ":unsupported");
            return new AgentToolResult(false, sentence);
        }

        try
        {
            var result = await CarryOutAsync(call, ct).ConfigureAwait(false);
            _logger.Info(AssistantOperations.Chat);
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.Error(AssistantOperations.Chat, exception);
            return new AgentToolResult(false, Strings.Format(Ar.Agent.Tool.Failed, Bidi.Isolate(call.Tool.ToString())));
        }
    }

    private Task<AgentToolResult> CarryOutAsync(AgentToolCall call, CancellationToken ct) => call.Tool switch
    {
        AgentToolKind.ReadFile => ReadFileAsync(call, ct),
        AgentToolKind.WriteFile => WriteFileAsync(call, ct),
        AgentToolKind.CreateBranch => CreateBranchAsync(call, ct),
        AgentToolKind.OpenPullRequest => OpenPullRequestAsync(call, ct),
        AgentToolKind.Comment => CommentAsync(call, ct),
        AgentToolKind.ReadRun => ReadRunAsync(call, ct),
        AgentToolKind.TriggerWorkflow => TriggerWorkflowAsync(call, ct),
        _ => MergeAsync(call, ct),
    };

    private async Task<AgentToolResult> ReadFileAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name) || string.IsNullOrWhiteSpace(call.Path))
        {
            return Failed(call);
        }

        var file = await _code.GetFileAsync(owner, name, call.Branch ?? "HEAD", call.Path!, ct).ConfigureAwait(false);

        return file is null || string.IsNullOrWhiteSpace(file.Text)
            ? new AgentToolResult(true, Ar.Agent.Tool.Empty)
            : new AgentToolResult(true, Strings.Format(Ar.Agent.Tool.Ran, AgentText.Change(call)), file.Text);
    }

    /// <summary>
    /// Writes one file and commits it. The blob hash the commit needs comes from reading the file first,
    /// which is also what proves the file is where the model says it is; a file that is not there is not
    /// created by this path, because creating one is a different decision than changing one.
    /// </summary>
    private async Task<AgentToolResult> WriteFileAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name)
            || string.IsNullOrWhiteSpace(call.Path)
            || string.IsNullOrWhiteSpace(call.Branch)
            || call.Content is null)
        {
            return Failed(call);
        }

        var draft = await _edits.OpenAsync(owner, name, call.Branch!, call.Path!, ct).ConfigureAwait(false);

        if (draft is null)
        {
            return Failed(call);
        }

        var commit = await _edits
            .CommitAsync(
                new FileCommitRequest(owner, name, call.Path!, call.Branch!, draft.BlobSha, call.Content, call.Message ?? AgentText.Change(call)),
                ct)
            .ConfigureAwait(false);

        return commit is null
            ? Failed(call)
            : new AgentToolResult(true, Strings.Format(Ar.Agent.Tool.Committed, Bidi.Isolate(call.Path), Bidi.Isolate(call.Branch), Bidi.Isolate(call.Repository)));
    }

    /// <summary>
    /// Creates one branch from another's current commit. The source is read first, so a branch is never
    /// built on a commit the app guessed at.
    /// </summary>
    private async Task<AgentToolResult> CreateBranchAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name)
            || string.IsNullOrWhiteSpace(call.Branch)
            || string.IsNullOrWhiteSpace(call.Source))
        {
            return Failed(call);
        }

        var created = await _edits.CreateBranchAsync(owner, name, call.Branch!, call.Source!, ct).ConfigureAwait(false);

        return created is null
            ? Failed(call)
            : new AgentToolResult(
                true,
                Strings.Format(Ar.Agent.Tool.BranchCreated, Bidi.Isolate(created.Branch), Bidi.Isolate(call.Source), Bidi.Isolate(call.Repository)));
    }

    /// <summary>
    /// Opens one pull request. It is a draft unless the call says <c>ready</c>, so nothing notifies a
    /// reviewer by accident; the title is required because a pull request without one is not a proposal
    /// anybody can read.
    /// </summary>
    private async Task<AgentToolResult> OpenPullRequestAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name)
            || string.IsNullOrWhiteSpace(call.Source)
            || string.IsNullOrWhiteSpace(call.Branch)
            || string.IsNullOrWhiteSpace(call.Title))
        {
            return Failed(call);
        }

        var draft = !string.Equals(call.Method, "ready", StringComparison.OrdinalIgnoreCase);

        var opened = await _pullRequests
            .CreatePullRequestAsync(owner, name, call.Source!, call.Branch!, call.Title!, call.Content ?? string.Empty, draft, ct)
            .ConfigureAwait(false);

        if (opened is null)
        {
            return Failed(call);
        }

        var sentence = opened.Draft
            ? Strings.Format(
                Ar.Agent.Tool.PullRequestOpenedDraft,
                opened.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Bidi.Isolate(call.Source),
                Bidi.Isolate(call.Branch),
                Bidi.Isolate(call.Repository))
            : Strings.Format(
                Ar.Agent.Tool.PullRequestOpened,
                opened.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Bidi.Isolate(call.Source),
                Bidi.Isolate(call.Branch),
                Bidi.Isolate(call.Repository));

        return new AgentToolResult(true, sentence, opened.HtmlUrl);
    }

    /// <summary>
    /// Starts one workflow run. GitHub answers with the run it started, so the sentence names that run
    /// and carries its address; when the answer has no number the sentence says so instead of inventing
    /// one, because a dispatch that did start must not read as a failure.
    /// </summary>
    private async Task<AgentToolResult> TriggerWorkflowAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name)
            || string.IsNullOrWhiteSpace(call.Workflow)
            || string.IsNullOrWhiteSpace(call.Branch))
        {
            return Failed(call);
        }

        var dispatched = await _actions
            .DispatchWorkflowAsync(owner, name, call.Workflow!, call.Branch!, null, ct)
            .ConfigureAwait(false);

        if (dispatched is null)
        {
            return Failed(call);
        }

        var sentence = dispatched.RunId is { } runId
            ? Strings.Format(
                Ar.Agent.Tool.WorkflowStarted,
                Bidi.Isolate(call.Workflow),
                Bidi.Isolate(call.Branch),
                Bidi.Isolate(call.Repository),
                runId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : Strings.Format(
                Ar.Agent.Tool.WorkflowStartedUnknown,
                Bidi.Isolate(call.Workflow),
                Bidi.Isolate(call.Branch),
                Bidi.Isolate(call.Repository));

        return new AgentToolResult(true, sentence, dispatched.HtmlUrl);
    }

    private async Task<AgentToolResult> CommentAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name) || call.Number is not { } number || string.IsNullOrWhiteSpace(call.Content))
        {
            return Failed(call);
        }

        var comment = await _issues.AddCommentAsync(owner, name, number, call.Content!, ct).ConfigureAwait(false);

        return comment is null
            ? Failed(call)
            : new AgentToolResult(true, Strings.Format(Ar.Agent.Tool.Commented, number, Bidi.Isolate(call.Repository)));
    }

    private async Task<AgentToolResult> ReadRunAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name) || call.RunId is not { } runId)
        {
            return Failed(call);
        }

        var run = await _actions.GetRunAsync(owner, name, runId, ct).ConfigureAwait(false);

        if (run is null)
        {
            return new AgentToolResult(true, Ar.Agent.Tool.Empty);
        }

        var text = Bidi.Isolate(run.WorkflowName) + " #" + Bidi.Isolate(run.RunNumber.ToString(System.Globalization.CultureInfo.InvariantCulture))
            + " " + Bidi.Isolate(run.Status) + " " + Bidi.Isolate(run.Conclusion ?? string.Empty);

        return new AgentToolResult(true, Strings.Format(Ar.Agent.Tool.Ran, AgentText.Change(call)), text);
    }

    private async Task<AgentToolResult> MergeAsync(AgentToolCall call, CancellationToken ct)
    {
        if (!TrySplit(call, out var owner, out var name) || call.Number is not { } number)
        {
            return Failed(call);
        }

        var method = call.Method switch
        {
            "squash" => PullRequestMergeMethod.Squash,
            "rebase" => PullRequestMergeMethod.Rebase,
            _ => PullRequestMergeMethod.Merge,
        };

        var result = await _pullRequests.MergeAsync(owner, name, number, method, ct).ConfigureAwait(false);

        return result.Merged
            ? new AgentToolResult(true, Strings.Format(Ar.Agent.Tool.Merged, number, Bidi.Isolate(call.Repository)))
            : Failed(call);
    }

    private static bool TrySplit(AgentToolCall call, out string owner, out string name)
    {
        var parts = call.Repository.Split('/', 2);
        owner = parts.Length == 2 ? parts[0] : string.Empty;
        name = parts.Length == 2 ? parts[1] : string.Empty;

        return parts.Length == 2;
    }

    private static AgentToolResult Failed(AgentToolCall call) =>
        new(false, Strings.Format(Ar.Agent.Tool.Failed, Bidi.Isolate(call.Tool.ToString())));
}
