using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Assistant;
using GhNvda.Services.Actions;
using GhNvda.Services.Code;
using GhNvda.Services.Issues;
using GhNvda.Services.PullRequests;
using GhNvda.Services.Credentials;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The tool loop: a model that asks for a file gets the file's text back and answers in words; a model
/// that asks for something the user did not grant gets the refusal sentence back and nothing runs.
/// </summary>
public class AssistantToolLoopTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ghnvda-tools-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task ACallTheUserGrantedRunsAndItsResultGoesBackToTheModel()
    {
        var code = new FakeCodeService();
        var provider = new ToolProvider(
            new[] { new AiStep(Text: "أقرأ الملف.", CallId: "call-1", Call: ReadCall(), ArgumentsJson: "{\"repository\":\"owner/name\",\"path\":\"src/app.cs\"}") },
            new[] { new AiStep(Text: "الملف يحوي صنفا واحدا.") });

        var session = Build(provider);
        session.Tools = new AgentToolRunner(code, new FakeEdits(), new FakeIssues(), new FakePullRequests(), new FakeActions(), new NullLogger(), () => AgentPermissions.None.With(AgentPermission.ReadFiles, true));

        var result = await session.SendAsync("اقرأ الملف", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Completed, result.Outcome);
        Assert.Equal(1, code.Calls);
        Assert.Contains("الملف يحوي صنفا واحدا.", result.Reply, StringComparison.Ordinal);
        Assert.Single(provider.LastRequest!.Exchanges);
        Assert.True(provider.LastRequest.Exchanges[0].Result.Ran);
        Assert.Equal("class C { }", provider.LastRequest.Exchanges[0].Result.Text);
        Assert.Equal("call-1", provider.LastRequest.Exchanges[0].CallId);
    }

    [Fact]
    public async Task ACallTheUserDidNotGrantRunsNothingAndTheModelHearsWhy()
    {
        var code = new FakeCodeService();
        var provider = new ToolProvider(
            new[] { new AiStep(CallId: "call-1", Call: ReadCall(), ArgumentsJson: "{}") },
            new[] { new AiStep(Text: "لا أملك الإذن.") });

        var session = Build(provider);
        session.Tools = new AgentToolRunner(code, new FakeEdits(), new FakeIssues(), new FakePullRequests(), new FakeActions(), new NullLogger(), () => AgentPermissions.None);

        var result = await session.SendAsync("اقرأ الملف", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Completed, result.Outcome);
        Assert.Equal(0, code.Calls);
        Assert.False(provider.LastRequest!.Exchanges[0].Result.Ran);
        Assert.Contains(
            Bidi.Isolate(AgentPermissions.NameOf(AgentPermission.ReadFiles)),
            provider.LastRequest.Exchanges[0].Result.Sentence,
            StringComparison.Ordinal);
        Assert.Contains(
            Bidi.Isolate(AgentPermissions.NameOf(AgentPermission.ReadFiles)),
            result.Reply,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACallTheAppCanCarryIsAnsweredWithWhatItDid()
    {
        var provider = new ToolProvider(
            new[] { new AiStep(CallId: "call-1", Call: new AgentToolCall(AgentToolKind.TriggerWorkflow, "owner/name", Branch: "main", Workflow: "ci.yml"), ArgumentsJson: "{}") },
            new[] { new AiStep(Text: "لا أستطيع.") });

        var session = Build(provider);
        session.Tools = new AgentToolRunner(new FakeCodeService(), new FakeEdits(), new FakeIssues(), new FakePullRequests(), new FakeActions(), new NullLogger(), () => AgentPermissions.None.With(AgentPermission.TriggerWorkflow, true));

        var result = await session.SendAsync("شغل البناء", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Completed, result.Outcome);
        Assert.Contains(Bidi.Isolate("ci.yml"), result.Reply, StringComparison.Ordinal);
        Assert.Single(provider.LastRequest!.Exchanges);
    }

    [Fact]
    public async Task AProviderWithoutToolsNeverReachesTheRunner()
    {
        var code = new FakeCodeService();
        var session = Build(new TextOnlyProvider());
        session.Tools = new AgentToolRunner(code, new FakeEdits(), new FakeIssues(), new FakePullRequests(), new FakeActions(), new NullLogger(), () => AgentPermissions.None.With(AgentPermission.ReadFiles, true));

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Completed, result.Outcome);
        Assert.Equal("مرحبا بك.", result.Reply);
        Assert.Equal(0, code.Calls);
    }

    private static AgentToolCall ReadCall() => new(AgentToolKind.ReadFile, "owner/name", Branch: "main", Path: "src/app.cs");

    private AssistantSession Build(IAiProvider provider)
    {
        Directory.CreateDirectory(_folder);

        var secrets = new ProtectedFileSecretStore(Path.Combine(_folder, "credentials"), new PassThroughProtector());
        var settings = new AssistantSettingsStore(Path.Combine(_folder, "assistant.json"));
        settings.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        settings.Settings.ActiveProvider = "google";
        settings.Settings.SetModels(AiProviderId.Google, new[] { "m-1" });
        settings.SaveAsync(CancellationToken.None).GetAwaiter().GetResult();

        return new AssistantSession(new[] { provider }, secrets, settings, new NullLogger());
    }

    private sealed class PassThroughProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plaintext) => plaintext.Reverse().ToArray();

        public byte[] Unprotect(byte[] ciphertext) => ciphertext.Reverse().ToArray();
    }

    /// <summary>A provider that answers each round from a script and keeps the last request it saw.</summary>
    private sealed class ToolProvider : IAiProvider, IAiToolProvider
    {
        private readonly Queue<AiStep[]> _rounds;

        public ToolProvider(params AiStep[][] rounds) => _rounds = new Queue<AiStep[]>(rounds);

        public AiProviderId Id => AiProviderId.Google;

        public bool Available => true;

        public bool RequiresKey => false;

        public AiToolRequest? LastRequest { get; private set; }

        public Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct) =>
            Task.FromResult(new AiModelCatalogue(new[] { new AiModel("m-1", "m-1") }));

        public async IAsyncEnumerable<string> StreamAsync(AiRequest request, string? secret, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }

        public async IAsyncEnumerable<AiStep> StreamStepsAsync(AiToolRequest request, string? secret, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            LastRequest = request;

            var steps = _rounds.Count > 0 ? _rounds.Dequeue() : Array.Empty<AiStep>();

            foreach (var step in steps)
            {
                await Task.Yield();
                yield return step;
            }
        }
    }

    /// <summary>A provider that answers in text and cannot ask for a tool.</summary>
    private sealed class TextOnlyProvider : IAiProvider
    {
        public AiProviderId Id => AiProviderId.Google;

        public bool Available => true;

        public bool RequiresKey => false;

        public Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct) =>
            Task.FromResult(new AiModelCatalogue(new[] { new AiModel("m-1", "m-1") }));

        public async IAsyncEnumerable<string> StreamAsync(AiRequest request, string? secret, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Yield();
            yield return "مرحبا بك.";
        }
    }

    private sealed class FakeCodeService : ICodeService
    {
        public int Calls { get; private set; }

        public Task<RepositoryTree?> GetTreeAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
            Task.FromResult<RepositoryTree?>(null);

        public Task<CodeFile?> GetFileAsync(string owner, string name, string branch, string path, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult<CodeFile?>(new CodeFile(owner + "/" + name, branch, path, 12, CodeFileState.Text, 1, "class C { }", null));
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

    private sealed class FakeEdits : ICodeEditService
    {
        public Task<FileDraft?> OpenAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
            Task.FromResult<FileDraft?>(null);

        public Task<FileCommitResult?> CommitAsync(FileCommitRequest request, CancellationToken ct) =>
            Task.FromResult<FileCommitResult?>(null);

        public Task<CreatedBranch?> CreateBranchAsync(string owner, string name, string branch, string source, CancellationToken ct) =>
            Task.FromResult<CreatedBranch?>(new CreatedBranch(branch, "sha-1"));
    }

    private sealed class FakeIssues : IIssueService
    {
        public Task<PagedResult<IssueSummary>> GetIssuesAsync(string owner, string name, IssueQuery query, CancellationToken ct) => throw new NotSupportedException();

        public Task<IssueDetail?> GetIssueAsync(string owner, string name, int number, CancellationToken ct) => throw new NotSupportedException();

        public Task<IssueComposerOptions> GetComposerOptionsAsync(string owner, string name, CancellationToken ct) => throw new NotSupportedException();

        public Task<CreatedIssue> CreateIssueAsync(string owner, string name, NewIssueDraft draft, CancellationToken ct) => throw new NotSupportedException();

        public Task<CreatedComment> AddCommentAsync(string owner, string name, int number, string body, CancellationToken ct) => throw new NotSupportedException();

        public Task UpdateCommentAsync(string owner, string name, long commentId, string body, CancellationToken ct) => throw new NotSupportedException();

        public Task SetIssueStateAsync(string owner, string name, int number, IssueState state, CancellationToken ct) => throw new NotSupportedException();

        public Task<UpdatedIssue> UpdateIssueAsync(string owner, string name, int number, IssueEditDraft draft, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<SubIssueSummary>> GetSubIssuesAsync(string owner, string name, int number, PagedRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task AddSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct) => throw new NotSupportedException();

        public Task RemoveSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakePullRequests : IPullRequestService
    {
        public Task<PagedResult<PullRequestSummary>> GetPullRequestsAsync(string owner, string name, PullRequestQuery query, CancellationToken ct) => throw new NotSupportedException();

        public Task<PullRequestDetail?> GetPullRequestAsync(string owner, string name, int number, CancellationToken ct) => throw new NotSupportedException();

        public Task<PullRequestReviewResult> SubmitReviewAsync(string owner, string name, int number, PullRequestReviewVerdict verdict, string body, CancellationToken ct) => throw new NotSupportedException();

        public Task<PullRequestMergeResult> MergeAsync(string owner, string name, int number, PullRequestMergeMethod method, CancellationToken ct) => throw new NotSupportedException();

        public Task<CreatedPullRequest?> CreatePullRequestAsync(string owner, string name, string head, string baseBranch, string title, string body, bool draft, CancellationToken ct) =>
            Task.FromResult<CreatedPullRequest?>(new CreatedPullRequest(3, "https://github.com/owner/name/pull/3", draft));
    }

    private sealed class FakeActions : IActionService
    {
        public Task<PagedResult<WorkflowRunSummary>> GetRunsAsync(string owner, string name, PagedRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task<WorkflowRunDetail> GetRunAsync(string owner, string name, long runId, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<WorkflowArtifact>> GetArtifactsAsync(string owner, string name, long runId, PagedRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task ReRunAsync(string owner, string name, long runId, CancellationToken ct) => throw new NotSupportedException();

        public Task ReRunFailedJobsAsync(string owner, string name, long runId, CancellationToken ct) => throw new NotSupportedException();

        public Task CancelRunAsync(string owner, string name, long runId, CancellationToken ct) => throw new NotSupportedException();

        public Task<WorkflowDispatchResult?> DispatchWorkflowAsync(string owner, string name, string workflow, string branch, IReadOnlyDictionary<string, string>? inputs, CancellationToken ct) =>
            Task.FromResult<WorkflowDispatchResult?>(new WorkflowDispatchResult(99, "https://api.github.com/repos/owner/name/actions/runs/99", "https://github.com/owner/name/actions/runs/99"));
    }

    private sealed class NullLogger : IAppLogger
    {
        public event EventHandler<LogEntry>? EntryWritten
        {
            add { }
            remove { }
        }

        public void Info(string operation, string? messageKey = null, params object?[] args)
        {
        }

        public void Warning(string operation, string? messageKey = null, params object?[] args)
        {
        }

        public void Error(string operation, Exception exception, string? messageKey = null, params object?[] args)
        {
        }

        public void Error(string operation, GitHubError error, string? messageKey = null, params object?[] args)
        {
        }
    }
}
