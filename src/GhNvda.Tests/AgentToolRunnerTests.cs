using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Actions;
using GhNvda.Services.Assistant;
using GhNvda.Services.Code;
using GhNvda.Services.Issues;
using GhNvda.Services.PullRequests;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The tool runner: the gate stops an ungranted call before anything happens, a granted action runs
/// through the app's own service, an action this build does not carry says so instead of pretending, and
/// every call leaves a line in the log.
/// </summary>
public class AgentToolRunnerTests
{
    [Fact]
    public async Task AnUngrantedCallNeverReachesTheService()
    {
        var code = new FakeCodeService();
        var runner = Runner(code: code);

        var result = await runner.RunAsync(Read(), CancellationToken.None);

        Assert.False(result.Ran);
        Assert.Null(result.Text);
        Assert.Equal(0, code.Calls);
        Assert.Contains(Bidi.Isolate(AgentPermissions.NameOf(AgentPermission.ReadFiles)), result.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGrantedReadReturnsTheFilesText()
    {
        var code = new FakeCodeService();
        var runner = Runner(code: code, grants: AgentPermissions.None.With(AgentPermission.ReadFiles, true));

        var result = await runner.RunAsync(Read(), CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Equal("class C { }", result.Text);
        Assert.Equal(1, code.Calls);
        Assert.Equal("owner", code.Owner);
        Assert.Equal("src/app.cs", code.Path);
    }

    [Fact]
    public async Task ACreateBranchNamesBothBranches()
    {
        var edits = new FakeEditService();
        var runner = Runner(edits: edits, grants: AgentPermissions.None.With(AgentPermission.BranchAndCommit, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.CreateBranch, "owner/name", Branch: "feature/x", Source: "main"),
            CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Equal("feature/x", edits.Created);
        Assert.Equal("main", edits.CreatedFrom);
        Assert.Contains(Bidi.Isolate("feature/x"), result.Sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("main"), result.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APullRequestOpensAsADraftUnlessItIsAskedForReady()
    {
        var pullRequests = new FakePullRequestService();
        var runner = Runner(pullRequests: pullRequests, grants: AgentPermissions.None.With(AgentPermission.BranchAndCommit, true));

        var draft = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.OpenPullRequest, "owner/name", Branch: "main", Source: "feature/x", Title: "add M"),
            CancellationToken.None);

        Assert.True(draft.Ran);
        Assert.True(pullRequests.Draft);
        Assert.Equal("feature/x", pullRequests.Head);
        Assert.Equal("main", pullRequests.BaseBranch);
        Assert.Equal("add M", pullRequests.Title);
        Assert.Contains(Bidi.Isolate("feature/x"), draft.Sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("main"), draft.Sentence, StringComparison.Ordinal);

        var ready = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.OpenPullRequest, "owner/name", Branch: "main", Source: "feature/x", Title: "add M", Method: "ready"),
            CancellationToken.None);

        Assert.True(ready.Ran);
        Assert.False(pullRequests.Draft);
    }

    [Fact]
    public async Task APullRequestWithoutATitleIsNotOpened()
    {
        var pullRequests = new FakePullRequestService();
        var runner = Runner(pullRequests: pullRequests, grants: AgentPermissions.None.With(AgentPermission.BranchAndCommit, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.OpenPullRequest, "owner/name", Branch: "main", Source: "feature/x"),
            CancellationToken.None);

        Assert.False(result.Ran);
        Assert.Equal(0, pullRequests.Calls);
    }

    [Fact]
    public async Task TriggeringAWorkflowNamesTheRunItStarted()
    {
        var actions = new FakeActionService();
        var runner = Runner(actions: actions, grants: AgentPermissions.None.With(AgentPermission.TriggerWorkflow, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.TriggerWorkflow, "owner/name", Branch: "main", Workflow: "ci.yml"),
            CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Equal("ci.yml", actions.Workflow);
        Assert.Equal("main", actions.Ref);
        Assert.Contains(Bidi.Isolate("ci.yml"), result.Sentence, StringComparison.Ordinal);
        Assert.Contains("99", result.Sentence, StringComparison.Ordinal);
        Assert.Contains("runs/99", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADispatchWithoutARunNumberStillCountsAsStarted()
    {
        var actions = new FakeActionService { RunId = null };
        var runner = Runner(actions: actions, grants: AgentPermissions.None.With(AgentPermission.TriggerWorkflow, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.TriggerWorkflow, "owner/name", Branch: "main", Workflow: "ci.yml"),
            CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Contains(Bidi.Isolate("ci.yml"), result.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryCallLeavesALineInTheLog()
    {
        var logger = new RecordingLogger();
        var runner = Runner(logger: logger);

        await runner.RunAsync(Read(), CancellationToken.None);

        Assert.True(logger.Warnings > 0);
    }

    [Fact]
    public async Task AWriteCommitsTheNewTextOnTopOfTheBlobItRead()
    {
        var edits = new FakeEditService();
        var runner = Runner(edits: edits, grants: AgentPermissions.None.With(AgentPermission.BranchAndCommit, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.WriteFile, "owner/name", Branch: "feature/x", Path: "src/app.cs", Content: "class C { int M() => 1; }", Message: "add M"),
            CancellationToken.None);

        Assert.True(result.Ran);
        var sent = Assert.IsType<FileCommitRequest>(edits.Committed);
        Assert.Equal("sha-1", sent.BlobSha);
        Assert.Equal("class C { int M() => 1; }", sent.Content);
        Assert.Equal("add M", sent.Message);
        Assert.Equal("feature/x", sent.Branch);
        Assert.Equal("src/app.cs", sent.Path);
        Assert.Contains(Bidi.Isolate("src/app.cs"), result.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWriteDoesNotCreateAFileThatIsNotThere()
    {
        var edits = new FakeEditService { Draft = null };
        var runner = Runner(edits: edits, grants: AgentPermissions.None.With(AgentPermission.BranchAndCommit, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.WriteFile, "owner/name", Branch: "feature/x", Path: "src/new.cs", Content: "class N { }"),
            CancellationToken.None);

        Assert.False(result.Ran);
        Assert.Null(edits.Committed);
    }

    [Fact]
    public async Task AWriteWithoutABranchIsNotSent()
    {
        var edits = new FakeEditService();
        var runner = Runner(edits: edits, grants: AgentPermissions.None.With(AgentPermission.BranchAndCommit, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.WriteFile, "owner/name", Path: "src/app.cs", Content: "class C { }"),
            CancellationToken.None);

        Assert.False(result.Ran);
        Assert.Null(edits.Committed);
    }

    [Fact]
    public async Task ACommentGoesToTheNumberTheCallNames()
    {
        var issues = new FakeIssueService();
        var runner = Runner(issues: issues, grants: AgentPermissions.None.With(AgentPermission.Comment, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.Comment, "owner/name", Number: 42, Content: "looks right to me"),
            CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Equal(42, issues.Number);
        Assert.Equal("looks right to me", issues.Body);
        Assert.Contains("42", result.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACommentWithoutABodyIsNotSent()
    {
        var issues = new FakeIssueService();
        var runner = Runner(issues: issues, grants: AgentPermissions.None.With(AgentPermission.Comment, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.Comment, "owner/name", Number: 42),
            CancellationToken.None);

        Assert.False(result.Ran);
        Assert.Equal(0, issues.Calls);
    }

    [Fact]
    public async Task AMergeUsesTheMethodTheCallNames()
    {
        var pullRequests = new FakePullRequestService();
        var runner = Runner(pullRequests: pullRequests, grants: AgentPermissions.None.With(AgentPermission.MergeDefaultBranch, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.MergePullRequest, "owner/name", Branch: "main", Source: "feature/x", Number: 7, Method: "squash"),
            CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Equal(PullRequestMergeMethod.Squash, pullRequests.Method);
        Assert.Equal(7, pullRequests.Number);
        Assert.Contains("7", result.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMergeGitHubRefusedIsNotReportedAsMerged()
    {
        var pullRequests = new FakePullRequestService { Merged = false };
        var runner = Runner(pullRequests: pullRequests, grants: AgentPermissions.None.With(AgentPermission.MergeDefaultBranch, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.MergePullRequest, "owner/name", Branch: "main", Source: "feature/x", Number: 7),
            CancellationToken.None);

        Assert.False(result.Ran);
    }

    [Fact]
    public async Task AReadRunReturnsWhatTheRunSays()
    {
        var actions = new FakeActionService();
        var runner = Runner(actions: actions, grants: AgentPermissions.None.With(AgentPermission.ReadFiles, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.ReadRun, "owner/name", RunId: 99),
            CancellationToken.None);

        Assert.True(result.Ran);
        Assert.NotNull(result.Text);
        Assert.Contains("ci", result.Text, StringComparison.Ordinal);
        Assert.Contains("success", result.Text, StringComparison.Ordinal);
    }

    private static AgentToolRunner Runner(
        FakeCodeService? code = null,
        FakeEditService? edits = null,
        FakeIssueService? issues = null,
        FakePullRequestService? pullRequests = null,
        FakeActionService? actions = null,
        RecordingLogger? logger = null,
        AgentPermissions? grants = null) =>
        new(
            code ?? new FakeCodeService(),
            edits ?? new FakeEditService(),
            issues ?? new FakeIssueService(),
            pullRequests ?? new FakePullRequestService(),
            actions ?? new FakeActionService(),
            logger ?? new RecordingLogger(),
            () => grants ?? AgentPermissions.None);

    private static AgentToolCall Read() => new(
        AgentToolKind.ReadFile,
        "owner/name",
        Branch: "main",
        Path: "src/app.cs");

    private sealed class FakeCodeService : ICodeService
    {
        public int Calls { get; private set; }

        public string? Owner { get; private set; }

        public string? Path { get; private set; }

        public Task<RepositoryTree?> GetTreeAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
            Task.FromResult<RepositoryTree?>(null);

        public Task<CodeFile?> GetFileAsync(string owner, string name, string branch, string path, CancellationToken ct)
        {
            Calls++;
            Owner = owner;
            Path = path;

            return Task.FromResult<CodeFile?>(new CodeFile(
                owner + "/" + name,
                branch,
                path,
                12,
                CodeFileState.Text,
                1,
                "class C { }",
                null));
        }

        public Task<CommitDetail?> GetCommitAsync(string owner, string name, string sha, CancellationToken ct) =>
            Task.FromResult<CommitDetail?>(null);

        public Task<RefList?> GetRefsAsync(string owner, string name, CancellationToken ct) =>
            Task.FromResult<RefList?>(null);

        public Task<PagedResult<CommitSummary>> GetCommitsAsync(
            string owner,
            string name,
            string branch,
            string? path,
            PagedRequest request,
            CancellationToken ct) =>
            Task.FromResult(PagedResult<CommitSummary>.Empty);

        public Task<BlameFile?> GetBlameAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
            Task.FromResult<BlameFile?>(null);
    }

    private sealed class FakeEditService : ICodeEditService
    {
        public FileDraft? Draft { get; init; } = new("owner/name", "feature/x", "src/app.cs", "sha-1", 12, CodeFileState.Text, 1, "class C { }");

        public FileCommitRequest? Committed { get; private set; }

        public Task<FileDraft?> OpenAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
            Task.FromResult(Draft);

        public Task<FileCommitResult?> CommitAsync(FileCommitRequest request, CancellationToken ct)
        {
            Committed = request;

            return Task.FromResult<FileCommitResult?>(new FileCommitResult("sha-2", request.Branch, request.Path, request.Message, DateTimeOffset.UnixEpoch));
        }

        public string? Created { get; private set; }

        public string? CreatedFrom { get; private set; }

        public Task<CreatedBranch?> CreateBranchAsync(string owner, string name, string branch, string source, CancellationToken ct)
        {
            Created = branch;
            CreatedFrom = source;

            return Task.FromResult<CreatedBranch?>(new CreatedBranch(branch, "sha-1"));
        }
    }

    private sealed class FakeIssueService : IIssueService
    {
        public int Calls { get; private set; }

        public int Number { get; private set; }

        public string? Body { get; private set; }

        public Task<PagedResult<IssueSummary>> GetIssuesAsync(string owner, string name, IssueQuery query, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IssueDetail?> GetIssueAsync(string owner, string name, int number, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IssueComposerOptions> GetComposerOptionsAsync(string owner, string name, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<CreatedIssue> CreateIssueAsync(string owner, string name, NewIssueDraft draft, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<CreatedComment> AddCommentAsync(string owner, string name, int number, string body, CancellationToken ct)
        {
            Calls++;
            Number = number;
            Body = body;

            return Task.FromResult(new CreatedComment(1, "https://github.com/owner/name/issues/" + number));
        }

        public Task UpdateCommentAsync(string owner, string name, long commentId, string body, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task SetIssueStateAsync(string owner, string name, int number, IssueState state, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<UpdatedIssue> UpdateIssueAsync(string owner, string name, int number, IssueEditDraft draft, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<SubIssueSummary>> GetSubIssuesAsync(string owner, string name, int number, PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task AddSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task RemoveSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakePullRequestService : IPullRequestService
    {
        public bool Merged { get; init; } = true;

        public int Calls { get; private set; }

        public bool Draft { get; private set; }

        public string? Head { get; private set; }

        public string? BaseBranch { get; private set; }

        public string? Title { get; private set; }

        public Task<CreatedPullRequest?> CreatePullRequestAsync(string owner, string name, string head, string baseBranch, string title, string body, bool draft, CancellationToken ct)
        {
            Calls++;
            Head = head;
            BaseBranch = baseBranch;
            Title = title;
            Draft = draft;

            return Task.FromResult<CreatedPullRequest?>(new CreatedPullRequest(11, "https://github.com/owner/name/pull/11", draft));
        }

        public int Number { get; private set; }

        public PullRequestMergeMethod Method { get; private set; }

        public Task<PagedResult<PullRequestSummary>> GetPullRequestsAsync(string owner, string name, PullRequestQuery query, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PullRequestDetail?> GetPullRequestAsync(string owner, string name, int number, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PullRequestReviewResult> SubmitReviewAsync(string owner, string name, int number, PullRequestReviewVerdict verdict, string body, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PullRequestMergeResult> MergeAsync(string owner, string name, int number, PullRequestMergeMethod method, CancellationToken ct)
        {
            Number = number;
            Method = method;

            return Task.FromResult(new PullRequestMergeResult(Merged, "sha-merge"));
        }
    }

    private sealed class FakeActionService : IActionService
    {
        public long? RunId { get; init; } = 99;

        public string? Workflow { get; private set; }

        public string? Ref { get; private set; }

        public Task<WorkflowDispatchResult?> DispatchWorkflowAsync(string owner, string name, string workflow, string branch, IReadOnlyDictionary<string, string>? inputs, CancellationToken ct)
        {
            Workflow = workflow;
            Ref = branch;

            return Task.FromResult<WorkflowDispatchResult?>(
                new WorkflowDispatchResult(RunId, "https://api.github.com/repos/owner/name/actions/runs/99", "https://github.com/owner/name/actions/runs/99"));
        }
        public Task<PagedResult<WorkflowRunSummary>> GetRunsAsync(string owner, string name, PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<WorkflowArtifact>> GetArtifactsAsync(string owner, string name, long runId, PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task ReRunAsync(string owner, string name, long runId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task ReRunFailedJobsAsync(string owner, string name, long runId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task CancelRunAsync(string owner, string name, long runId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WorkflowRunDetail> GetRunAsync(string owner, string name, long runId, CancellationToken ct) =>
            Task.FromResult(new WorkflowRunDetail(
                runId,
                owner + "/" + name,
                "ci",
                3,
                "main",
                "push",
                "completed",
                "success",
                "abc1234",
                1,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                Array.Empty<WorkflowJob>()));
    }

    private sealed class RecordingLogger : IAppLogger
    {
        public int Warnings { get; private set; }

        public event EventHandler<LogEntry>? EntryWritten
        {
            add { }
            remove { }
        }

        public void Info(string operation, string? messageKey = null, params object?[] args)
        {
        }

        public void Warning(string operation, string? messageKey = null, params object?[] args) => Warnings++;

        public void Error(string operation, Exception exception, string? messageKey = null, params object?[] args)
        {
        }

        public void Error(string operation, GitHubError error, string? messageKey = null, params object?[] args)
        {
        }
    }
}
