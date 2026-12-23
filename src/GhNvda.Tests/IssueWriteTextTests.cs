using System.IO;
using System.Text.Json;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Issues;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The Arabic of the write path, checked without a window.
///
/// Three things are pinned here. A success sentence names the issue and the repository, and no sentence
/// carries an Arabic-Indic digit. A failure sentence says that nothing changed, so a screen cannot word a
/// failure as if it succeeded. And every sentence is catalog text with its Latin values isolated, so the
/// number and the repository keep their own order inside the Arabic around them.
/// </summary>
public class IssueWriteTextTests
{
    private const string Repository = "octocat/hello-world";

    [Fact]
    public void TheCreatedSentenceNamesTheIssueNumberAndTheRepository()
    {
        var text = IssueText.Created(412, Repository);

        Assert.Contains("412", text, StringComparison.Ordinal);
        Assert.Contains(Repository, text, StringComparison.Ordinal);
        Assert.Contains(Bidi.LeftToRightIsolate.ToString(), text, StringComparison.Ordinal);
        Assert.Equal(Bidi.PopDirectionalIsolate, text[^2]);
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("edit")]
    [InlineData("close")]
    [InlineData("reopen")]
    public void EveryCompletionSentenceNamesTheIssueAndTheRepository(string which)
    {
        var text = which switch
        {
            "comment" => IssueText.CommentAdded(412, Repository),
            "edit" => IssueText.CommentUpdated(412, Repository),
            "close" => IssueText.Closed(412, Repository),
            _ => IssueText.Reopened(412, Repository),
        };

        Assert.Contains("412", text, StringComparison.Ordinal);
        Assert.Contains(Repository, text, StringComparison.Ordinal);
        Assert.True(Bidi.HasControls(text), which + " does not isolate its Latin values: " + text);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("comment")]
    [InlineData("edit")]
    [InlineData("close")]
    [InlineData("reopen")]
    public void EveryFailureSentenceSaysThatNothingHappened(string which)
    {
        var error = new GitHubError(GitHubErrorKind.Permission, "issue.create", 403, "req-1", "Resource not accessible");

        var text = which switch
        {
            "create" => IssueText.CreateFailed(error),
            "comment" => IssueText.CommentFailed(error),
            "edit" => IssueText.CommentUpdateFailed(error),
            "close" => IssueText.CloseFailed(error),
            _ => IssueText.ReopenFailed(error),
        };

        // The negation comes first: "لم يُنشأ البلاغ" is the sentence, never "أُنشئ".
        Assert.StartsWith("لم ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("أُنشئ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("أُضيف", text, StringComparison.Ordinal);

        // The reason is the classified Arabic sentence, not the developer detail.
        Assert.Contains(ErrorText.Body(error), text, StringComparison.Ordinal);
        Assert.DoesNotContain("Resource not accessible", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureWithNoAnswerDoesNotClaimThatNothingWasCreated()
    {
        // A dropped connection is not an answer. The issue may exist, so the sentence must not say it does not.
        var network = new GitHubError(GitHubErrorKind.Network, "issue.create", null, null, "connection reset");

        var text = IssueText.CreateFailed(network);

        Assert.Contains("لم يتأكد", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Issue.Write.ErrorCreate.Split('{')[0].Trim(), text, StringComparison.Ordinal);
        Assert.Contains(ErrorText.Body(network), text, StringComparison.Ordinal);

        // The same rule holds for every write, not only for creation.
        Assert.Contains("لم يتأكد", IssueText.CommentFailed(network), StringComparison.Ordinal);
        Assert.Contains("لم يتأكد", IssueText.CommentUpdateFailed(network), StringComparison.Ordinal);
        Assert.Contains("لم يتأكد", IssueText.CloseFailed(network), StringComparison.Ordinal);
        Assert.Contains("لم يتأكد", IssueText.ReopenFailed(network), StringComparison.Ordinal);
    }

    [Fact]
    public void TheConfirmationListsOneFactPerLineAndNamesWhatWillBeSent()
    {
        var draft = new NewIssueDraft("NVDA reads the list twice", "Steps to reproduce.", new[] { "bug", "a11y" }, "hubot");

        var question = IssueText.ConfirmCreate(draft, Repository);
        var lines = question.Split('\n');

        Assert.Equal(4, lines.Length);
        Assert.Contains(Repository, lines[0], StringComparison.Ordinal);
        Assert.Contains("NVDA reads the list twice", lines[0], StringComparison.Ordinal);
        Assert.Contains("bug", lines[1], StringComparison.Ordinal);
        Assert.Contains("a11y", lines[1], StringComparison.Ordinal);
        Assert.Contains("hubot", lines[2], StringComparison.Ordinal);
        Assert.Contains("هل", lines[3], StringComparison.Ordinal);
    }

    [Fact]
    public void AConfirmationWithNoLabelsAndNoAssigneeSaysSoInsteadOfShowingNothing()
    {
        var question = IssueText.ConfirmCreate(
            new NewIssueDraft("A title", null, Array.Empty<string>(), null),
            Repository);

        Assert.Contains(Ar.Issue.View.NoLabels, question, StringComparison.Ordinal);
        Assert.Contains(Ar.Issue.Compose.NoAssignee, question, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCloseAndReopenQuestionsCarryTheNumberAndTheRepository()
    {
        var close = IssueText.ConfirmClose(412, Repository);
        var reopen = IssueText.ConfirmReopen(412, Repository);

        Assert.Contains("412", close, StringComparison.Ordinal);
        Assert.Contains(Repository, close, StringComparison.Ordinal);
        Assert.Contains("412", reopen, StringComparison.Ordinal);
        Assert.Contains(Repository, reopen, StringComparison.Ordinal);
        Assert.NotEqual(close, reopen);
    }

    [Fact]
    public void WhatGitHubDidNotApplyIsSaidInItsOwnSentence()
    {
        var labels = IssueText.DroppedLabels(new[] { "bug", "a11y" });
        var assignee = IssueText.DroppedAssignee("hubot");

        Assert.Contains("bug", labels, StringComparison.Ordinal);
        Assert.Contains("a11y", labels, StringComparison.Ordinal);
        Assert.Contains("hubot", assignee, StringComparison.Ordinal);
        Assert.True(Bidi.HasControls(labels));
        Assert.True(Bidi.HasControls(assignee));
    }

    [Fact]
    public void NoWriteSentenceCarriesAnArabicIndicDigit()
    {
        var draft = new NewIssueDraft("A title", "A body", new[] { "bug" }, "hubot");

        var sentences = new[]
        {
            IssueText.Created(412, Repository),
            IssueText.CommentAdded(412, Repository),
            IssueText.CommentUpdated(412, Repository),
            IssueText.Closed(412, Repository),
            IssueText.Reopened(412, Repository),
            IssueText.ConfirmCreate(draft, Repository),
            IssueText.ConfirmClose(412, Repository),
            IssueText.ConfirmReopen(412, Repository),
            IssueText.CreateFailed(new GitHubError(GitHubErrorKind.Network, "issue.create", null, null, "x")),
            IssueText.DroppedLabels(new[] { "bug" }),
        };

        foreach (var sentence in sentences)
        {
            foreach (var character in sentence)
            {
                Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + sentence);
                Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + sentence);
            }
        }
    }

    [Fact]
    public void EveryWriteSentenceIsCatalogText()
    {
        var catalog = Catalog();
        var draft = new NewIssueDraft("A title", null, new[] { "bug" }, "hubot");
        var error = new GitHubError(GitHubErrorKind.Validation, "issue.create", 422, null, "bad");

        var sentences = new[]
        {
            IssueText.Created(412, Repository),
            IssueText.CommentAdded(412, Repository),
            IssueText.CommentUpdated(412, Repository),
            IssueText.Closed(412, Repository),
            IssueText.Reopened(412, Repository),
            IssueText.ConfirmCreate(draft, Repository),
            IssueText.ConfirmClose(412, Repository),
            IssueText.ConfirmReopen(412, Repository),
            IssueText.CreateFailed(error),
            IssueText.CommentFailed(error),
            IssueText.CommentUpdateFailed(error),
            IssueText.CloseFailed(error),
            IssueText.ReopenFailed(error),
            IssueText.DroppedLabels(new[] { "bug" }),
            IssueText.DroppedAssignee("hubot"),
        };

        foreach (var sentence in sentences)
        {
            Assert.True(
                catalog.Any(value => Holds(value, sentence)),
                "no catalog template holds this sentence: " + sentence);
        }
    }

    /// <summary>True when the text starts with the template's first run, which is how a filled sentence is matched back.</summary>
    private static bool Holds(string template, string text)
    {
        var head = template.Split('{')[0];

        return head.Length > 0 && text.StartsWith(head, StringComparison.Ordinal);
    }

    private static HashSet<string> Catalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json");
        var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;

        return new HashSet<string>(catalog.Values, StringComparer.Ordinal);
    }
}
