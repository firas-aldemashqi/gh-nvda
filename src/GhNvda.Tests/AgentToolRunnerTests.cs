using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Assistant;
using GhNvda.Services.Code;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The tool runner: the gate stops an ungranted call before anything happens, a granted action runs, an
/// action this build does not carry says so instead of pretending, and every call leaves a line in the
/// log.
/// </summary>
public class AgentToolRunnerTests
{
    [Fact]
    public async Task AnUngrantedCallNeverReachesTheService()
    {
        var code = new FakeCodeService();
        var runner = new AgentToolRunner(code, new RecordingLogger(), () => AgentPermissions.None);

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
        var runner = new AgentToolRunner(code, new RecordingLogger(), () => AgentPermissions.None.With(AgentPermission.ReadFiles, true));

        var result = await runner.RunAsync(Read(), CancellationToken.None);

        Assert.True(result.Ran);
        Assert.Equal("class C { }", result.Text);
        Assert.Equal(1, code.Calls);
        Assert.Equal("owner", code.Owner);
        Assert.Equal("src/app.cs", code.Path);
    }

    [Fact]
    public async Task AnActionThisBuildDoesNotCarrySaysSo()
    {
        var code = new FakeCodeService();
        var runner = new AgentToolRunner(code, new RecordingLogger(), () => AgentPermissions.None
            .With(AgentPermission.MergeDefaultBranch, true));

        var result = await runner.RunAsync(
            new AgentToolCall(AgentToolKind.MergePullRequest, "owner/name", Branch: "main", Source: "feature/x", Method: "squash"),
            CancellationToken.None);

        Assert.False(result.Ran);
        Assert.Contains(AgentToolRunner.Availability, result.Sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("MergePullRequest"), result.Sentence, StringComparison.Ordinal);
        Assert.Equal(0, code.Calls);
    }

    [Fact]
    public async Task EveryCallLeavesALineInTheLog()
    {
        var logger = new RecordingLogger();
        var runner = new AgentToolRunner(new FakeCodeService(), logger, () => AgentPermissions.None);

        await runner.RunAsync(Read(), CancellationToken.None);

        Assert.True(logger.Warnings > 0);
    }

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

        public void Error(string operation, GhNvda.Contracts.Models.GitHubError error, string? messageKey = null, params object?[] args)
        {
        }
    }
}
