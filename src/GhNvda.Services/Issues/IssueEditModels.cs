using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// One issue as the edit screen holds it before anything is sent: the title, the description, the labels
/// and the assignees. It is built from what GitHub reported when the issue was read, so the form opens on
/// the issue's own values instead of on empty fields a reader would have to retype.
///
/// The title is the only required part, which is GitHub's rule. An empty label list and an empty assignee
/// list are meaningful values here: they are how the screen says "no labels" and "no assignee", and the
/// update endpoint treats an empty array as a request to remove them all.
/// </summary>
public sealed record IssueEditDraft(
    string Title,
    string? Body,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees)
{
    /// <summary>True when the draft has no title, which is the one thing that stops it being sent.</summary>
    public bool IsMissingTitle => string.IsNullOrWhiteSpace(Title);

    /// <summary>The draft an issue's own values make, so the form opens on what the issue says now.</summary>
    public static IssueEditDraft FromDetail(IssueDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        return new IssueEditDraft(detail.Title, detail.Body, detail.Labels, detail.Assignees);
    }
}

/// <summary>
/// What GitHub reports after an issue was updated: its number, its address, and the title, labels and
/// assignees it now carries. The last two are read back for the same reason a creation reads them: GitHub
/// drops labels and assignees without push access and still answers 200, so the difference between what
/// was asked for and what was applied is a fact the screen has to be able to say out loud.
/// https://docs.github.com/en/rest/issues/issues#update-an-issue
/// </summary>
public sealed record UpdatedIssue(
    int Number,
    string HtmlUrl,
    string Title,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees);

/// <summary>
/// One sub-issue: the number, title and state of an issue that is a child of the issue being read.
/// GitHub reports a sub-issue as an issue, so these are the three fields of it this screen shows.
/// https://docs.github.com/en/rest/issues/sub-issues#list-sub-issues
/// </summary>
public sealed record SubIssueSummary(
    int Number,
    string Title,
    IssueState State,
    string HtmlUrl);
