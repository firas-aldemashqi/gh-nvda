using GhNvda.Contracts.Localization;
using GhNvda.Services.Assistant;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The three-day review of what the assistant may do: it appears once per period, only when something is
/// granted, and its list is read from the grants so it cannot disagree with the gate.
/// </summary>
public class PermissionReviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.FromHours(3));

    [Fact]
    public void NothingIsShownWhenNothingIsGranted()
    {
        Assert.False(PermissionReview.IsDue(AgentPermissions.None, null, Now));
    }

    [Fact]
    public void ItIsDueWhenSomethingIsGrantedAndItWasNeverReviewed()
    {
        var granted = AgentPermissions.None.With(AgentPermission.ReadFiles, true);

        Assert.True(PermissionReview.IsDue(granted, null, Now));
    }

    [Fact]
    public void ItIsNotDueAgainInsideTheThreeDays()
    {
        var granted = AgentPermissions.None.With(AgentPermission.Comment, true);

        Assert.False(PermissionReview.IsDue(granted, Now.AddDays(-2), Now));
        Assert.True(PermissionReview.IsDue(granted, Now.AddDays(-3), Now));
    }

    [Fact]
    public void DismissingItRestartsTheThreeDays()
    {
        var granted = AgentPermissions.None.With(AgentPermission.Comment, true);

        Assert.True(PermissionReview.IsDue(granted, Now.AddDays(-4), Now));
        Assert.False(PermissionReview.IsDue(granted, Now, Now));
    }

    [Fact]
    public void TheListIsTheGrantedPermissionsInTheDialogsOrder()
    {
        var granted = AgentPermissions.None
            .With(AgentPermission.ReadFiles, true)
            .With(AgentPermission.MergeDefaultBranch, true);

        var lines = PermissionReview.Lines(granted);

        Assert.Equal(2, lines.Count);
        Assert.Contains(Bidi.Isolate(AgentPermissions.NameOf(AgentPermission.MergeDefaultBranch)), lines[0], StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate(AgentPermissions.NameOf(AgentPermission.ReadFiles)), lines[1], StringComparison.Ordinal);
        Assert.Contains(AgentPermissions.SentenceOf(AgentPermission.MergeDefaultBranch), lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheListFollowsTheGrantsAndHasNoCopyOfItsOwn()
    {
        var granted = AgentPermissions.None.With(AgentPermission.Comment, true);
        Assert.Single(PermissionReview.Lines(granted));

        var revoked = granted.With(AgentPermission.Comment, false);
        Assert.Empty(PermissionReview.Lines(revoked));
        Assert.False(PermissionReview.IsDue(revoked, null, Now));
    }

    [Fact]
    public void TheQuestionIsOneSentence()
    {
        Assert.False(string.IsNullOrWhiteSpace(PermissionReview.Question));
        Assert.EndsWith("؟", PermissionReview.Question, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheGrantsSurviveTheSettingsFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ghnvda-review-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "assistant.json");

        try
        {
            var store = new AssistantSettingsStore(path);
            await store.LoadAsync(CancellationToken.None);
            store.Settings.SetPermissions(AgentPermissions.None.With(AgentPermission.TriggerWorkflow, true).With(AgentPermission.ReadFiles, true));
            store.Settings.PermissionsReviewedAt = Now;
            await store.SaveAsync(CancellationToken.None);

            var reloaded = new AssistantSettingsStore(path);
            await reloaded.LoadAsync(CancellationToken.None);

            Assert.True(reloaded.Settings.Permissions.Grants(AgentPermission.TriggerWorkflow));
            Assert.True(reloaded.Settings.Permissions.Grants(AgentPermission.ReadFiles));
            Assert.False(reloaded.Settings.Permissions.Grants(AgentPermission.MergeDefaultBranch));
            Assert.Equal(2, reloaded.Settings.Permissions.GrantedCount);
            Assert.Equal(Now, reloaded.Settings.PermissionsReviewedAt);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
