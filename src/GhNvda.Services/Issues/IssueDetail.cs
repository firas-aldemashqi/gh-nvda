using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// One issue as the detail screen reads it. Every field here is one GitHub reports for an issue and one
/// the Arabic catalog already has a key for: the state pair, the author and the creation time, the
/// description, the labels, the assignees, the milestone and the comments.
/// The frozen <see cref="IssueSummary"/> stays exactly as WP0 fixed it; this type adds the fields the
/// list does not need, and nothing here is invented.
/// </summary>
public sealed record IssueDetail(
    string RepositoryFullName,
    int Number,
    string Title,
    IssueState State,
    IssueStateReason? StateReason,
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees,
    string? MilestoneTitle,
    string? Body,
    IReadOnlyList<IssueComment> Comments,
    bool ViewerCanUpdate = false);

/// <summary>
/// One comment on an issue: its author, its time and its body, plus the two facts the write path needs.
/// <see cref="Id"/> is GitHub's database id for the comment, which is the value the update endpoint takes;
/// zero means GitHub did not report one, and the screen then offers no edit. <see cref="ViewerDidAuthor"/>
/// is GitHub's own answer to whether the signed-in account wrote this comment, so the edit action is
/// offered on the user's own comments only, without the app comparing a login string.
/// </summary>
public sealed record IssueComment(
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    string Body,
    long Id = 0,
    bool ViewerDidAuthor = false);

/// <summary>
/// Why a closed issue was closed. GitHub reports three values, and the catalog has a key for each
/// closed state the reader can hear: completed, not planned, and reopened.
/// </summary>
public enum IssueStateReason
{
    /// <summary>Closed because the work is done.</summary>
    Completed,

    /// <summary>Closed without doing the work.</summary>
    NotPlanned,

    /// <summary>The issue was reopened after being closed.</summary>
    Reopened,
}

/// <summary>How the issue list is ordered. One value per sort key the catalog already defines.</summary>
public enum IssueSort
{
    /// <summary>Newest first.</summary>
    Newest,

    /// <summary>Oldest first.</summary>
    Oldest,

    /// <summary>Most comments first.</summary>
    MostCommented,

    /// <summary>Recently updated first. The default, because it is what a reader usually wants.</summary>
    RecentlyUpdated,
}

/// <summary>
/// What a caller asks the issue list for: which states, in what order, and which page.
/// A null <see cref="State"/> means both open and closed, which is GitHub's own default for the list.
/// </summary>
public sealed record IssueQuery(
    IssueState? State = null,
    IssueSort Sort = IssueSort.RecentlyUpdated,
    PagedRequest? Page = null)
{
    /// <summary>The first page, open and closed, recently updated first.</summary>
    public static IssueQuery First { get; } = new(null, IssueSort.RecentlyUpdated, PagedRequest.First);

    /// <summary>The page request, defaulting to the first page when the caller left it out.</summary>
    public PagedRequest Request => Page ?? PagedRequest.First;
}
