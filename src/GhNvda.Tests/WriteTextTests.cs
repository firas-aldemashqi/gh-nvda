using GhNvda.Contracts.Localization;
using GhNvda.Services.Releases;
using GhNvda.Services.Repositories;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The sentences the write screens show. They are built in one place so they can be checked here without a
/// window: what a draft says, what publishing one says, and what the repository forms say before they send
/// anything.
/// </summary>
public class WriteTextTests
{
    [Fact]
    public void ACreatedDraftIsAnnouncedAsADraft()
    {
        var draft = new ReleaseInfo("v1.3.0", "1.3.0", true, false, false, null, DateTimeOffset.UnixEpoch, "firas", null, Array.Empty<ReleaseAsset>(), 0);

        var sentence = ReleaseWriteText.Created(draft, "firas/qalam");

        Assert.Contains(Ar.Release.List.Draft, sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("firas/qalam", sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void APublishedReleaseNamesItsRepository()
    {
        var published = new ReleaseInfo("v1.3.0", "1.3.0", false, false, true, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "firas", null, Array.Empty<ReleaseAsset>(), 0);

        var sentence = ReleaseWriteText.Created(published, "firas/qalam");

        Assert.Contains("firas/qalam", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Release.List.Draft, sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void TheQuestionBeforeACreateSaysWhatEachFlagMeans()
    {
        var draft = new NewReleaseDraft("v1.3.0", "1.3.0", "ملاحظات", IsDraft: true, IsPrerelease: true);

        var question = ReleaseWriteText.ConfirmCreate(draft, "firas/qalam");

        Assert.Contains("v1.3.0", question, StringComparison.Ordinal);
        Assert.Contains(Ar.Release.Write.CreateDraftNote, question, StringComparison.Ordinal);
        Assert.Contains(Ar.Release.Write.CreatePreNote, question, StringComparison.Ordinal);
    }

    [Fact]
    public void PublishingADraftSaysSoAndKeepingItADraftSaysSo()
    {
        var publishing = new ReleaseChanges("1.3.0", "ملاحظات", IsDraft: false, IsPrerelease: false);
        var keeping = new ReleaseChanges("1.3.0", "ملاحظات", IsDraft: true, IsPrerelease: false);

        var published = ReleaseWriteText.ConfirmUpdate(publishing, "1.3.0", "firas/qalam", wasDraft: true);
        var stillDraft = ReleaseWriteText.ConfirmUpdate(keeping, "1.3.0", "firas/qalam", wasDraft: true);

        Assert.Contains(Ar.Release.Write.PublishNote, published, StringComparison.Ordinal);
        Assert.Contains(Ar.Release.Write.CreateDraftNote, stillDraft, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Release.Write.PublishNote, stillDraft, StringComparison.Ordinal);
    }

    [Fact]
    public void ATagWithASpaceIsRefusedBeforeAnythingIsSent()
    {
        Assert.True(ReleaseWriteText.IsUsableTag("v1.3.0"));
        Assert.True(ReleaseWriteText.IsUsableTag("release/1.3.0"));
        Assert.False(ReleaseWriteText.IsUsableTag("v1.3.0 beta"));
        Assert.False(ReleaseWriteText.IsUsableTag("v1.3.0?"));
        Assert.False(ReleaseWriteText.IsUsableTag("   "));
    }

    [Fact]
    public void TheQuestionBeforeAForkNamesTheNewNameOnlyWhenThereIsOne()
    {
        var without = RepositoryWriteText.ConfirmFork("octocat/hello-world", null);
        var with = RepositoryWriteText.ConfirmFork("octocat/hello-world", " my-fork ");

        Assert.Contains("octocat/hello-world", without, StringComparison.Ordinal);
        Assert.DoesNotContain("my-fork", without, StringComparison.Ordinal);
        Assert.Contains("my-fork", with, StringComparison.Ordinal);
    }

    [Fact]
    public void TheVisibilityLineAppearsOnlyWhenTheVisibilityChanges()
    {
        var privateChange = new RepositorySettingsChange("وصف", true, new[] { "nvda" });
        var sameVisibility = new RepositorySettingsChange("وصف", false, new[] { "nvda" });

        var withLine = RepositoryWriteText.ConfirmSettings(privateChange, visibilityChanged: true);
        var withoutLine = RepositoryWriteText.ConfirmSettings(sameVisibility, visibilityChanged: false);

        Assert.Contains(Ar.Repo.Write.Settings.ConfirmPrivate, withLine, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Repo.Write.Settings.ConfirmPrivate, withoutLine, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Repo.Write.Settings.ConfirmPublic, withoutLine, StringComparison.Ordinal);
    }

    [Fact]
    public void ACollaboratorRowReadsThePermissionInArabic()
    {
        var row = RepositoryWriteText.DescribeCollaborator(new CollaboratorInfo("salma", RepositoryPermissions.Push));

        Assert.Contains("salma", row, StringComparison.Ordinal);
        Assert.Contains(Ar.Repo.Write.Permission.Push, row, StringComparison.Ordinal);
        Assert.DoesNotContain("push", row, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySentenceCarriesTheValuesItPromises()
    {
        // A placeholder that reached the screen as "{0}" would be read out loud by NVDA.
        var sentences = new[]
        {
            ReleaseWriteText.Deleted("1.3.0", "v1.3.0"),
            ReleaseWriteText.Updated("1.3.0"),
            ReleaseWriteText.UploadStarted("setup.exe"),
            ReleaseWriteText.UploadFinished("setup.exe"),
            ReleaseWriteText.UploadFailed("setup.exe"),
            RepositoryWriteText.CollaboratorCount(3),
            RepositoryWriteText.TopicCount(2),
            RepositoryWriteText.CollaboratorChanged("salma", RepositoryPermissions.Pull),
            RepositoryWriteText.CollaboratorRemoved("omar"),
            RepositoryWriteText.Created(new GhNvda.Contracts.Models.RepositorySummary(1, "firas", "qalam", null, false, "main", null, 0, DateTimeOffset.UnixEpoch)),
        };

        foreach (var sentence in sentences)
        {
            Assert.False(string.IsNullOrWhiteSpace(sentence));
            Assert.DoesNotContain("{0}", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("{1}", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("{2}", sentence, StringComparison.Ordinal);
        }
    }
}
