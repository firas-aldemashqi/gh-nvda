using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// Every Arabic sentence an issue screen shows, built in one place so it can be tested without a window
/// and so the list, the detail screen and the announcements never word the same fact differently.
/// Nothing here invents a field: each line is made from a value GitHub reports and a catalog key that
/// already exists for it.
/// </summary>
public static class IssueText
{
    /// <summary>The accessible name of one issue row.</summary>
    public static string DescribeRow(IssueSummary issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        return Strings.Format(
            Ar.Issue.List.Item.A11y,
            Bidi.Isolate(NumberText.Format(issue.Number)),
            Bidi.Isolate(issue.Title),
            Bidi.Isolate(issue.AuthorLogin),
            CommentCount(issue.CommentCount),
            Strings.Format(Ar.Issue.List.Item.Updated, Bidi.Isolate(DateText.Format(issue.UpdatedAt))));
    }

    /// <summary>The count of comments as a short Arabic phrase, including the "no comments" case.</summary>
    public static string CommentCount(int count) => count <= 0
        ? Ar.Issue.List.Comments.None
        : Strings.Format(Ar.Issue.List.Comments.Count, NumberText.Format(count));

    /// <summary>The state of an issue, with the reason when it was closed one of the ways GitHub reports.</summary>
    public static string StateName(IssueState state, IssueStateReason? reason)
    {
        if (state == IssueState.Open)
        {
            return Ar.Issue.View.State.Open;
        }

        return reason switch
        {
            IssueStateReason.Completed => Ar.Issue.View.State.ClosedAsCompleted,
            IssueStateReason.NotPlanned => Ar.Issue.View.State.ClosedAsNotPlanned,
            _ => Ar.Issue.View.State.Closed,
        };
    }

    /// <summary>The line that names the repository an issue belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Issue.List.Repository, Bidi.Isolate(fullName));

    /// <summary>
    /// The metadata block of the detail screen: state, who opened it and when, when it changed, labels,
    /// assignees, milestone and the comment count. One line per fact, so a reader can step through them.
    /// </summary>
    public static IReadOnlyList<string> MetadataLines(IssueDetail issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        var lines = new List<string>
        {
            Strings.Format(Ar.Common.Label.Line, Ar.Issue.Detail.State.Label, StateName(issue.State, issue.StateReason)),
            Strings.Format(Ar.Issue.View.OpenedBy, Bidi.Isolate(issue.AuthorLogin), Bidi.Isolate(DateText.Format(issue.CreatedAt))),
            Strings.Format(Ar.Issue.Detail.Updated, Bidi.Isolate(DateText.Format(issue.UpdatedAt))),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Issue.View.Labels,
                issue.Labels.Count == 0 ? Ar.Issue.View.NoLabels : Bidi.Isolate(Join(issue.Labels))),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Issue.View.Assignees,
                issue.Assignees.Count == 0 ? Ar.Issue.View.NoAssignees : Bidi.Isolate(Join(issue.Assignees))),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Issue.View.Milestone,
                string.IsNullOrWhiteSpace(issue.MilestoneTitle) ? Ar.Issue.View.NoMilestone : Bidi.Isolate(issue.MilestoneTitle!)),
            Strings.Format(Ar.Common.Label.Line, Ar.Issue.View.Comments.Title, CommentCount(issue.Comments.Count)),
        };

        return lines;
    }

    /// <summary>The accessible name of one comment row: its number, who wrote it and when.</summary>
    public static string DescribeComment(int oneBasedIndex, IssueComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);

        return Strings.Format(
            Ar.Issue.Detail.Comment.A11y,
            Bidi.Isolate(NumberText.Format(oneBasedIndex)),
            Bidi.Isolate(comment.AuthorLogin),
            Bidi.Isolate(DateText.Format(comment.CreatedAt)));
    }

    /// <summary>The element id a screen restores focus to for this issue.</summary>
    public static string FocusId(int number) => "issue:" + NumberText.Format(number);

    /// <summary>The element id a screen restores focus to for one comment.</summary>
    public static string CommentFocusId(int zeroBasedIndex) => "comment:" + NumberText.Format(zeroBasedIndex);

    /// <summary>Joins values with the Arabic comma the catalog defines, never a Latin one.</summary>
    public static string Join(IReadOnlyList<string> values) =>
        string.Join(Ar.Common.List.Separator + " ", values);
}
