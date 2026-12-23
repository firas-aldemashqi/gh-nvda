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

    /// <summary>
    /// The one sentence spoken after an issue was created: what exists and where, with its number.
    /// Every value in it is isolated, so the number and the repository keep their own order inside the
    /// Arabic sentence.
    /// </summary>
    public static string Created(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.Created, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after a comment was added to an issue.</summary>
    public static string CommentAdded(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.CommentAdded, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after the account's own comment was edited.</summary>
    public static string CommentUpdated(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.CommentUpdated, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after an issue was closed.</summary>
    public static string Closed(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.Closed, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after an issue was reopened.</summary>
    public static string Reopened(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.Reopened, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>
    /// What a failed creation says: first that nothing was created, then the classified reason in Arabic.
    /// The failure sentence is built here, not at the screen, so no path can show a success word after a
    /// request that did not succeed.
    /// </summary>
    public static string CreateFailed(GitHubError error) =>
        Failure(Ar.Issue.Write.ErrorCreate, error);

    /// <summary>What a failed comment says: the comment was not added, and why.</summary>
    public static string CommentFailed(GitHubError error) =>
        Failure(Ar.Issue.Write.ErrorComment, error);

    /// <summary>What a failed comment edit says: the edit was not saved, and why.</summary>
    public static string CommentUpdateFailed(GitHubError error) =>
        Failure(Ar.Issue.Write.ErrorCommentUpdate, error);

    /// <summary>What a failed close says: the issue is still open, and why.</summary>
    public static string CloseFailed(GitHubError error) =>
        Failure(Ar.Issue.Write.ErrorClose, error);

    /// <summary>What a failed reopen says: the issue is still closed, and why.</summary>
    public static string ReopenFailed(GitHubError error) =>
        Failure(Ar.Issue.Write.ErrorReopen, error);

    /// <summary>
    /// One failure sentence for a write. A failure GitHub answered says what did not happen. A failure
    /// that never produced an answer cannot say that: the request may have reached GitHub and been
    /// applied, so the sentence says the outcome is unconfirmed and points at the screen to check before
    /// trying again. Saying "nothing was created" there is how a reader ends up with two issues.
    /// </summary>
    private static string Failure(string notDoneTemplate, GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var template = Unconfirmed(error) ? Ar.Issue.Write.Unconfirmed : notDoneTemplate;

        return Strings.Format(template, ErrorText.Body(error));
    }

    /// <summary>
    /// True for the failures where GitHub never said what happened: a transport failure, or a reply the app
    /// could not read. Every other kind is an answer, and an answer that did not apply the write.
    /// </summary>
    private static bool Unconfirmed(GitHubError error) =>
        error.Kind is GitHubErrorKind.Network or GitHubErrorKind.Unknown or GitHubErrorKind.Canceled;

    /// <summary>
    /// The question the confirmation step reads out before an issue is created: the repository, the
    /// title, the labels and the assignee, one per line, so the reader hears exactly what will be sent.
    /// </summary>
    public static string ConfirmCreate(NewIssueDraft draft, string repositoryFullName)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return Strings.Format(
            Ar.Issue.Write.ConfirmCreateBody,
            Bidi.Isolate(repositoryFullName),
            Bidi.Isolate(draft.Title.Trim()),
            draft.Labels.Count == 0 ? Ar.Issue.View.NoLabels : Bidi.Isolate(Join(draft.Labels)),
            string.IsNullOrWhiteSpace(draft.Assignee) ? Ar.Issue.Compose.NoAssignee : Bidi.Isolate(draft.Assignee!));
    }

    /// <summary>The question the confirmation step reads out before an issue is closed.</summary>
    public static string ConfirmClose(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.ConfirmCloseBody, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The question the confirmation step reads out before an issue is reopened.</summary>
    public static string ConfirmReopen(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Write.ConfirmReopenBody, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>
    /// What GitHub did not apply, when it accepted an issue but dropped the labels: it does that silently
    /// without push access, and a reader who asked for labels has to hear that they are not there.
    /// </summary>
    public static string DroppedLabels(IReadOnlyList<string> labels) =>
        Strings.Format(Ar.Issue.Write.DroppedLabels, Bidi.Isolate(Join(labels)));

    /// <summary>What GitHub did not apply, when it accepted an issue but dropped the assignee.</summary>
    public static string DroppedAssignee(string login) =>
        Strings.Format(Ar.Issue.Write.DroppedAssignee, Bidi.Isolate(login));

    /// <summary>The element id a screen restores focus to for one comment.</summary>
    public static string CommentFocusId(int zeroBasedIndex) => "comment:" + NumberText.Format(zeroBasedIndex);

    /// <summary>Joins values with the Arabic comma the catalog defines, never a Latin one.</summary>
    public static string Join(IReadOnlyList<string> values) =>
        string.Join(Ar.Common.List.Separator + " ", values);
}
