using GhNvda.Contracts.Localization;
using GhNvda.Services.Assistant;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The permission gate: nothing granted by default, a grant that makes an action possible, the two calls
/// that confirm even when granted, and a sentence that names what will change. These are the user's own
/// rules, so they are pinned here rather than left to the screen.
/// </summary>
public class AgentGateTests
{
    [Fact]
    public void NothingRunsUntilItIsGranted()
    {
        foreach (var tool in Enum.GetValues<AgentToolKind>())
        {
            var decision = AgentGate.Decide(AgentPermissions.None, Call(tool));

            Assert.Equal(AgentDecisionKind.Refused, decision.Kind);
            Assert.False(decision.Runs);
            Assert.Contains(Bidi.Isolate(AgentPermissions.NameOf(decision.Permission)), decision.Sentence, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AGrantedReadRunsWithoutAsking()
    {
        var permissions = AgentPermissions.None.With(AgentPermission.ReadFiles, true);
        var decision = AgentGate.Decide(permissions, Call(AgentToolKind.ReadFile));

        Assert.Equal(AgentDecisionKind.Allowed, decision.Kind);
        Assert.True(decision.Runs);
    }

    [Fact]
    public void AGrantedMergeRunsWithoutASecondPrompt()
    {
        var permissions = AgentPermissions.None.With(AgentPermission.MergeDefaultBranch, true);
        var decision = AgentGate.Decide(permissions, Call(AgentToolKind.MergePullRequest));

        Assert.Equal(AgentDecisionKind.Allowed, decision.Kind);
        Assert.True(decision.Runs);
    }

    [Fact]
    public void AWriteToTheDefaultBranchRunsWhenThatPermissionIsGranted()
    {
        var granted = AgentPermissions.None.With(AgentPermission.WriteDefaultBranch, true);
        var call = Call(AgentToolKind.WriteFile) with { TargetIsDefaultBranch = true };

        Assert.Equal(AgentDecisionKind.Allowed, AgentGate.Decide(granted, call).Kind);

        // The same write on a branch of its own belongs to the branch permission, not this one.
        var onBranch = call with { TargetIsDefaultBranch = false };
        Assert.Equal(AgentPermission.BranchAndCommit, AgentGate.PermissionFor(onBranch));
    }

    [Fact]
    public void AWriteOnTheDefaultBranchNeedsTheWritePermissionNotTheBranchOne()
    {
        var branchOnly = AgentPermissions.None.With(AgentPermission.BranchAndCommit, true);
        var call = Call(AgentToolKind.WriteFile) with { TargetIsDefaultBranch = true };

        Assert.Equal(AgentDecisionKind.Refused, AgentGate.Decide(branchOnly, call).Kind);
    }

    [Fact]
    public void EveryToolMapsToExactlyOnePermission()
    {
        Assert.Equal(AgentPermission.ReadFiles, AgentGate.PermissionFor(Call(AgentToolKind.ReadFile)));
        Assert.Equal(AgentPermission.ReadFiles, AgentGate.PermissionFor(Call(AgentToolKind.ReadRun)));
        Assert.Equal(AgentPermission.BranchAndCommit, AgentGate.PermissionFor(Call(AgentToolKind.CreateBranch)));
        Assert.Equal(AgentPermission.BranchAndCommit, AgentGate.PermissionFor(Call(AgentToolKind.Commit)));
        Assert.Equal(AgentPermission.BranchAndCommit, AgentGate.PermissionFor(Call(AgentToolKind.OpenPullRequest)));
        Assert.Equal(AgentPermission.Comment, AgentGate.PermissionFor(Call(AgentToolKind.Comment)));
        Assert.Equal(AgentPermission.TriggerWorkflow, AgentGate.PermissionFor(Call(AgentToolKind.TriggerWorkflow)));
        Assert.Equal(AgentPermission.MergeDefaultBranch, AgentGate.PermissionFor(Call(AgentToolKind.MergePullRequest)));
    }

    [Fact]
    public void ARefusalNamesTheActionAndTheMissingPermission()
    {
        var merge = Call(AgentToolKind.MergePullRequest) with { Source = "feature/login", Branch = "main", Method = "squash" };
        var decision = AgentGate.Decide(AgentPermissions.None, merge);

        // Both halves have to be there: what it would have done, and what would allow it. A refusal
        // that names neither is useless to a reader who cannot see the dialog.
        Assert.Contains(Bidi.Isolate("feature/login"), decision.Sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("main"), decision.Sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("squash"), decision.Sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate(AgentPermissions.NameOf(AgentPermission.MergeDefaultBranch)), decision.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void TheChangeSentenceNamesTheRepositoryAndTheBranches()
    {
        var merge = Call(AgentToolKind.MergePullRequest) with { Source = "feature/login", Branch = "main", Method = "squash" };
        var sentence = AgentText.Change(merge);

        Assert.Contains(Bidi.Isolate("feature/login"), sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("main"), sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("squash"), sentence, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("owner/name"), sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePermissionsAreListedMostPowerfulFirst()
    {
        Assert.Equal(AgentPermission.MergeDefaultBranch, AgentPermissions.All[0]);
        Assert.Equal(AgentPermission.ReadFiles, AgentPermissions.All[^1]);
        Assert.Equal(6, AgentPermissions.All.Count);
    }

    [Fact]
    public void EveryPermissionHasItsOwnNameAndSentence()
    {
        foreach (var permission in AgentPermissions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(AgentPermissions.NameOf(permission)));
            Assert.False(string.IsNullOrWhiteSpace(AgentPermissions.SentenceOf(permission)));
        }

        var names = AgentPermissions.All.Select(AgentPermissions.NameOf).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void AGrantChangesOnlyItsOwnPermission()
    {
        var permissions = AgentPermissions.None.With(AgentPermission.Comment, true);

        Assert.True(permissions.Grants(AgentPermission.Comment));
        Assert.Equal(1, permissions.GrantedCount);
        Assert.False(permissions.Grants(AgentPermission.ReadFiles));
    }

    private static AgentToolCall Call(AgentToolKind tool) => new(
        tool,
        "owner/name",
        Branch: "main",
        Source: "feature/x",
        Path: "src/app.cs",
        Method: "merge",
        Workflow: "build.yml");
}
