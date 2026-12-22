using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Issues;
using GhNvda.Services.Navigation;
using GhNvda.Services.Paging;
using GhNvda.Services.Repositories;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The checks behind the repository and issue screens. Everything a screen says is built in the services
/// layer, so it is testable here without a window: the row sentences, the metadata lines, the paging that
/// keeps a reader's place, and the focus id a back step restores.
/// </summary>
public class IssueScreensTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));

    private static IssueSummary Summary(int number = 412, int comments = 3) =>
        new(number, "Issue title from GitHub", IssueState.Open, "octocat", When, new[] { "bug" }, comments);

    private static IssueDetail Detail(IReadOnlyList<string>? labels = null, IReadOnlyList<IssueComment>? comments = null) =>
        new(
            "octocat/hello-world",
            412,
            "Issue title from GitHub",
            IssueState.Closed,
            IssueStateReason.Completed,
            "octocat",
            When.AddDays(-2),
            When,
            labels ?? new[] { "bug", "regression" },
            Array.Empty<string>(),
            null,
            "Full issue body.",
            comments ?? new[] { new IssueComment("hubot", When, "I agree.") });

    [Fact]
    public void AnIssueRowCarriesTheNumberTheTitleTheAuthorAndTheDate()
    {
        var text = IssueText.DescribeRow(Summary());

        Assert.Contains("412", text, StringComparison.Ordinal);
        Assert.Contains("Issue title from GitHub", text, StringComparison.Ordinal);
        Assert.Contains("octocat", text, StringComparison.Ordinal);
        Assert.Contains("2026", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIssueRowHasNoArabicIndicDigits()
    {
        var text = IssueText.DescribeRow(Summary(1234, 12));

        foreach (var character in text)
        {
            Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + text);
            Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + text);
        }
    }

    [Fact]
    public void AnIssueWithoutCommentsSaysSoInsteadOfZero()
    {
        Assert.Equal(Ar.Issue.List.Comments.None, IssueText.CommentCount(0));
        Assert.Contains("7", IssueText.CommentCount(7), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(IssueState.Open, null, "Open")]
    [InlineData(IssueState.Closed, null, "Closed")]
    [InlineData(IssueState.Closed, IssueStateReason.Completed, "Completed")]
    [InlineData(IssueState.Closed, IssueStateReason.NotPlanned, "NotPlanned")]
    public void TheStateIsNamedTheWayTheCatalogNamesIt(IssueState state, IssueStateReason? reason, string expected)
    {
        var actual = IssueText.StateName(state, reason);

        var wanted = expected switch
        {
            "Open" => Ar.Issue.View.State.Open,
            "Closed" => Ar.Issue.View.State.Closed,
            "Completed" => Ar.Issue.View.State.ClosedAsCompleted,
            _ => Ar.Issue.View.State.ClosedAsNotPlanned,
        };

        Assert.Equal(wanted, actual);
    }

    [Fact]
    public void TheMetadataBlockHasOneLinePerFactAndNamesTheMissingOnes()
    {
        var lines = IssueText.MetadataLines(Detail());

        Assert.Equal(7, lines.Count);
        Assert.Contains(lines, line => line.Contains(Ar.Issue.View.NoAssignees, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Ar.Issue.View.NoMilestone, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("octocat", StringComparison.Ordinal));
    }

    [Fact]
    public void TheMetadataBlockListsEveryLabelAndAssignee()
    {
        var issue = Detail(new[] { "bug", "regression" }) with { Assignees = new[] { "hubot" } };

        var lines = IssueText.MetadataLines(issue);

        Assert.Contains(lines, line => line.Contains("bug", StringComparison.Ordinal) && line.Contains("regression", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("hubot", StringComparison.Ordinal));
    }

    [Fact]
    public void ACommentRowIsNumberedFromOne()
    {
        var comment = new IssueComment("hubot", When, "I agree.");

        Assert.Contains("1", IssueText.DescribeComment(1, comment), StringComparison.Ordinal);
        Assert.Contains("hubot", IssueText.DescribeComment(1, comment), StringComparison.Ordinal);
    }

    [Fact]
    public void FocusIdsRoundTripTheNumberTheUserWasOn()
    {
        Assert.Equal("issue:412", IssueText.FocusId(412));
        Assert.Equal("comment:0", IssueText.CommentFocusId(0));
        Assert.Equal("repo:99", RepositoryText.FocusId(new RepositorySummary(99, "octocat", "hello-world", null, false, "main", "C#", 3, When)));
    }

    [Fact]
    public void ARepositoryRowIsPrivateOrPublicAndCarriesItsFullName()
    {
        var priv = new RepositorySummary(1, "octocat", "secret", null, true, "main", null, 0, When);
        var pub = new RepositorySummary(2, "octocat", "hello-world", null, false, "main", null, 0, When);

        Assert.Contains("octocat/secret", RepositoryText.Describe(priv), StringComparison.Ordinal);
        Assert.Contains(Ar.Repo.List.Visibility.Private, RepositoryText.Describe(priv), StringComparison.Ordinal);
        Assert.Contains(Ar.Repo.List.Visibility.Public, RepositoryText.Describe(pub), StringComparison.Ordinal);
    }

    [Fact]
    public void PagingAppendsAndKeepsWhatIsAlreadyThere()
    {
        var state = new PagingState<string>();

        var first = state.Append(new PagedResult<string>(new[] { "a", "b" }, "cursor-2", 4));
        var second = state.Append(new PagedResult<string>(new[] { "c", "d" }, null, 4));

        Assert.Equal(2, first);
        Assert.Equal(2, second);
        Assert.Equal(new[] { "a", "b", "c", "d" }, state.Items);
        Assert.False(state.HasMore);
        Assert.Equal(4, state.TotalCount);
    }

    [Fact]
    public void PagingKnowsWhenAnotherPageIsWaiting()
    {
        var state = new PagingState<string>();

        state.Append(new PagedResult<string>(new[] { "a" }, "cursor-2", 2));

        Assert.True(state.HasMore);
        Assert.Equal("cursor-2", state.NextCursor);
        Assert.False(state.IsEmpty);
    }

    [Fact]
    public void ResettingAPagedListDropsTheCursorToo()
    {
        var state = new PagingState<string>();
        state.Append(new PagedResult<string>(new[] { "a" }, "cursor-2", 2));

        state.Reset();

        Assert.Empty(state.Items);
        Assert.Null(state.NextCursor);
        Assert.False(state.HasMore);
        Assert.True(state.IsEmpty);
    }

    [Fact]
    public async Task RecordingFocusDoesNotReloadTheScreenButSurvivesABackStep()
    {
        var navigation = new NavigationService();
        var changes = 0;
        navigation.CurrentChanged += (_, _) => changes++;

        await navigation.NavigateAsync(new NavigationEntry("issues.list", ShellRegionId.List, "issues.list.title"), CancellationToken.None);
        Assert.Equal(1, changes);

        navigation.RecordFocus("issue:412");
        Assert.Equal(1, changes);

        await navigation.NavigateAsync(new NavigationEntry("issues.detail", ShellRegionId.Detail, "issue.view.title"), CancellationToken.None);
        await navigation.GoBackAsync(CancellationToken.None);

        Assert.Equal(3, changes);
        Assert.Equal("issues.list", navigation.Current?.ScreenId);
        Assert.Equal("issue:412", navigation.Current?.FocusElementId);
    }
}
