using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Issues;
using GhNvda.Services.Sample;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// What the issue edit screen, the Markdown preview and the attachment step say and do, tested without a
/// window: the preview's sentences, the confirmation of an edit, the file checks, and the writes the sample
/// session answers.
/// </summary>
public class IssueEditAndPreviewTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));

    private static IssueDetail Detail() => new(
        "firas/qalam",
        33,
        "السطر الطويل ينكسر في منتصف الكلمة",
        IssueState.Open,
        null,
        "firas",
        When.AddDays(-2),
        When,
        new[] { "خلل", "إتاحة" },
        new[] { "firas" },
        null,
        "نص البلاغ",
        Array.Empty<IssueComment>(),
        true);

    [Fact]
    public void TheDraftOfAnIssueOpensOnTheIssuesOwnValues()
    {
        var draft = IssueEditDraft.FromDetail(Detail());

        Assert.Equal("السطر الطويل ينكسر في منتصف الكلمة", draft.Title);
        Assert.Equal("نص البلاغ", draft.Body);
        Assert.Equal(new[] { "خلل", "إتاحة" }, draft.Labels);
        Assert.Equal(new[] { "firas" }, draft.Assignees);
        Assert.False(draft.IsMissingTitle);
    }

    [Fact]
    public void AConfirmationNamesTheIssueTheRepositoryAndEveryValueThatWillBeSent()
    {
        var draft = new IssueEditDraft("عنوان جديد", "وصف", new[] { "خلل" }, Array.Empty<string>());

        var text = IssueEditText.ConfirmSave(draft, "firas/qalam", 33);

        Assert.Contains("33", text, StringComparison.Ordinal);
        Assert.Contains("firas/qalam", text, StringComparison.Ordinal);
        Assert.Contains("عنوان جديد", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.View.NoAssignees, text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureThatNeverReachedGitHubSaysTheOutcomeIsUnconfirmed()
    {
        var error = GitHubError.Create(GitHubErrorKind.Network, "issue.edit", "no answer");

        var text = IssueEditText.SaveFailed(error);

        Assert.StartsWith(Bidi.Strip(Ar.Issue.Write.Unconfirmed.Split('{')[0].Trim()), Bidi.Strip(text), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePreviewTurnsEachConstructIntoOneSentence()
    {
        var text = MarkdownPreview.RenderText(
            "# عنوان\n\n- نقطة أولى\n\n1. نقطة مرقمة\n\n> اقتباس\n\nنص فيه **عريض** و[رابط](https://example.test)");

        Assert.Contains("عنوان", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.Preview.Bullet.Split('{')[0].Trim(), text, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.Preview.Ordered.Split('{')[0].Trim(), text, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.Preview.Quote.Split('{')[0].Trim(), text, StringComparison.Ordinal);
        Assert.Contains("https://example.test", text, StringComparison.Ordinal);
        Assert.DoesNotContain("**", text, StringComparison.Ordinal);
        Assert.DoesNotContain("](", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ACodeBlockKeepsItsCharactersAndSaysWhereItStartsAndEnds()
    {
        var text = MarkdownPreview.RenderText("```\nint x = 1;\n```");

        Assert.Contains(Ar.Issue.Preview.CodeStart, text, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.Preview.CodeEnd, text, StringComparison.Ordinal);
        Assert.Contains("int x = 1;", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyDescriptionHasNothingToPreview()
    {
        Assert.True(MarkdownPreview.IsEmpty("   "));
        Assert.Empty(MarkdownPreview.Render(null));
        Assert.Empty(MarkdownPreview.Render(""));
    }

    [Fact]
    public void ThePreviewNeverCarriesArabicIndicDigits()
    {
        var text = MarkdownPreview.RenderText("# عنوان 12\n\n1. نقطة\n\n| a | b |");

        foreach (var character in text)
        {
            Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + text);
            Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + text);
        }
    }

    [Fact]
    public void AFileThatDoesNotExistIsNotTakenAsAnAttachment()
    {
        var missing = Path.Combine(Path.GetTempPath(), "ghnvda-not-here-" + Guid.NewGuid().ToString("N") + ".png");

        var taken = IssueAttachments.TryAdd(missing, null, out var attachment, out var problem);

        Assert.False(taken);
        Assert.Null(attachment);
        Assert.Equal(IssueAttachmentProblem.NotFound, problem);
    }

    [Fact]
    public void AnEmptyPathSaysNothingWasChosen()
    {
        Assert.False(IssueAttachments.TryAdd("  ", null, out _, out var problem));
        Assert.Equal(IssueAttachmentProblem.NoPath, problem);
    }

    [Fact]
    public void AFileWithinTheLimitIsTakenAndLinkedWhenItHasAnAddress()
    {
        var path = Path.Combine(Path.GetTempPath(), "ghnvda-shot-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, new byte[64]);

        try
        {
            var taken = IssueAttachments.TryAdd(path, "https://github.com/user-attachments/assets/1", out var attachment, out var problem);

            Assert.True(taken);
            Assert.Equal(IssueAttachmentProblem.None, problem);
            Assert.NotNull(attachment);
            Assert.True(attachment!.HasUrl);
            Assert.Equal(IssueAttachmentKind.Image, attachment.Kind);
            Assert.Contains("](", attachment.Markdown(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ADescriptionWithAttachmentsGetsASectionAndOneWithoutIsUntouched()
    {
        var attachment = new IssueAttachment("shot.png", 1024, null);

        var body = IssueAttachments.AppendToBody("وصف البلاغ", new[] { attachment });

        Assert.Contains("وصف البلاغ", body, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.Attach.SectionHeading, body, StringComparison.Ordinal);
        Assert.Contains("shot.png", body, StringComparison.Ordinal);

        Assert.Equal("وصف البلاغ", IssueAttachments.AppendToBody("وصف البلاغ", Array.Empty<IssueAttachment>()));
    }

    [Fact]
    public void TheDocumentedLimitsAreTheOnesTheAppEnforces()
    {
        Assert.Equal(10L * 1024 * 1024, IssueAttachments.LimitFor(IssueAttachmentKind.Image));
        Assert.Equal(100L * 1024 * 1024, IssueAttachments.LimitFor(IssueAttachmentKind.Video));
        Assert.Equal(25L * 1024 * 1024, IssueAttachments.LimitFor(IssueAttachmentKind.Other));
    }

    [Fact]
    public void ASubIssueRowSaysItsNumberItsTitleAndItsState()
    {
        var text = IssueEditText.DescribeSubIssue(new SubIssueSummary(36, "التفاف النص", IssueState.Closed, string.Empty));

        Assert.Contains("36", text, StringComparison.Ordinal);
        Assert.Contains("التفاف النص", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.View.State.Closed, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSampleSessionAnswersAnEditAndItsSubIssues()
    {
        var service = new SampleIssues();

        var updated = await service.UpdateIssueAsync(
            "firas",
            "qalam",
            33,
            new IssueEditDraft("عنوان جديد", "وصف جديد", new[] { "خلل" }, new[] { "salma" }),
            CancellationToken.None);

        Assert.Equal(33, updated.Number);
        Assert.Equal("عنوان جديد", updated.Title);
        Assert.Equal(new[] { "salma" }, updated.Assignees);

        var subIssues = await service.GetSubIssuesAsync("firas", "qalam", 33, PagedRequest.First, CancellationToken.None);

        Assert.NotEmpty(subIssues.Items);
        Assert.All(subIssues.Items, row => Assert.False(string.IsNullOrWhiteSpace(row.Title)));
    }

    [Fact]
    public async Task ASampleEditWithoutATitleIsRejectedBeforeItIsSent()
    {
        var service = new SampleIssues();

        await Assert.ThrowsAsync<GitHubException>(() => service.UpdateIssueAsync(
            "firas",
            "qalam",
            33,
            new IssueEditDraft("  ", "وصف", Array.Empty<string>(), Array.Empty<string>()),
            CancellationToken.None));
    }
}
