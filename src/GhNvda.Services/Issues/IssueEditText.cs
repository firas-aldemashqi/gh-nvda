using System.IO;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// Every Arabic sentence the issue edit screen and the sub-issue list show, built in one place so they can
/// be tested without a window and so a confirmation, a success and a failure never word the same fact two
/// different ways. Nothing here invents a value: each line is made from what GitHub reported plus a
/// catalog key that names it.
/// </summary>
public static class IssueEditText
{
    /// <summary>The question read out before an edit is sent: what will change, in the order of the form.</summary>
    public static string ConfirmSave(IssueEditDraft draft, string repositoryFullName, int number)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return Strings.Format(
            Ar.Issue.Edit.ConfirmBody,
            Bidi.Isolate(NumberText.Format(number)),
            Bidi.Isolate(repositoryFullName),
            Bidi.Isolate(draft.Title.Trim()),
            Bidi.Isolate(draft.Labels.Count == 0 ? Ar.Issue.View.NoLabels : IssueText.Join(draft.Labels)),
            Bidi.Isolate(draft.Assignees.Count == 0 ? Ar.Issue.View.NoAssignees : IssueText.Join(draft.Assignees)));
    }

    /// <summary>The one sentence spoken after an issue was updated.</summary>
    public static string Saved(int number, string repositoryFullName) =>
        Strings.Format(Ar.Issue.Edit.Saved, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>What a failed edit says: nothing changed, and why.</summary>
    public static string SaveFailed(GitHubError error) => Failure(Ar.Issue.Edit.ErrorSave, error);

    /// <summary>The accessible name of one sub-issue row: its number, its title and its state.</summary>
    public static string DescribeSubIssue(SubIssueSummary subIssue)
    {
        ArgumentNullException.ThrowIfNull(subIssue);

        return Strings.Format(
            Ar.Issue.Sub.Item.A11y,
            Bidi.Isolate(NumberText.Format(subIssue.Number)),
            Bidi.Isolate(subIssue.Title),
            IssueText.StateName(subIssue.State, null));
    }

    /// <summary>The question read out before a sub-issue is added.</summary>
    public static string ConfirmAdd(int subIssueNumber, int number, string repositoryFullName) =>
        Strings.Format(
            Ar.Issue.Sub.ConfirmAddBody,
            Bidi.Isolate(NumberText.Format(subIssueNumber)),
            Bidi.Isolate(NumberText.Format(number)),
            Bidi.Isolate(repositoryFullName));

    /// <summary>The question read out before a sub-issue is removed.</summary>
    public static string ConfirmRemove(int subIssueNumber, int number, string repositoryFullName) =>
        Strings.Format(
            Ar.Issue.Sub.ConfirmRemoveBody,
            Bidi.Isolate(NumberText.Format(subIssueNumber)),
            Bidi.Isolate(NumberText.Format(number)),
            Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after a sub-issue was added.</summary>
    public static string SubIssueAdded(int subIssueNumber, int number, string repositoryFullName) =>
        Strings.Format(
            Ar.Issue.Sub.Added,
            Bidi.Isolate(NumberText.Format(subIssueNumber)),
            Bidi.Isolate(NumberText.Format(number)),
            Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after a sub-issue was removed.</summary>
    public static string SubIssueRemoved(int subIssueNumber, int number, string repositoryFullName) =>
        Strings.Format(
            Ar.Issue.Sub.Removed,
            Bidi.Isolate(NumberText.Format(subIssueNumber)),
            Bidi.Isolate(NumberText.Format(number)),
            Bidi.Isolate(repositoryFullName));

    /// <summary>What a failed sub-issue addition says: nothing changed, and why.</summary>
    public static string SubIssueAddFailed(GitHubError error) => Failure(Ar.Issue.Sub.ErrorAdd, error);

    /// <summary>What a failed sub-issue removal says: nothing changed, and why.</summary>
    public static string SubIssueRemoveFailed(GitHubError error) => Failure(Ar.Issue.Sub.ErrorRemove, error);

    /// <summary>The accessible name of one attachment row: its file name, its size and whether it has an address.</summary>
    public static string DescribeAttachment(IssueAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        return Strings.Format(
            Ar.Issue.Attach.Item.A11y,
            Bidi.Isolate(attachment.FileName),
            Bidi.Isolate(SizeText.Format(attachment.SizeBytes)),
            attachment.HasUrl ? Ar.Issue.Attach.Item.Linked : Ar.Issue.Attach.Item.NotLinked);
    }

    /// <summary>What a file that was not taken says, and what GitHub allows for its kind.</summary>
    public static string AttachmentProblem(IssueAttachmentProblem problem, string? path)
    {
        switch (problem)
        {
            case IssueAttachmentProblem.NoPath:
                return Ar.Issue.Attach.NoPath;

            case IssueAttachmentProblem.NotFound:
                return Strings.Format(Ar.Issue.Attach.NotFound, Bidi.Isolate(path ?? string.Empty));

            case IssueAttachmentProblem.TooLarge:
                return Strings.Format(
                    Ar.Issue.Attach.TooLarge,
                    Bidi.Isolate(Path.GetFileName(path ?? string.Empty)),
                    IssueAttachments.LimitSentence(IssueAttachments.KindOf(path)));

            default:
                return string.Empty;
        }
    }

    /// <summary>The element id a screen restores focus to for one sub-issue row.</summary>
    public static string SubIssueFocusId(int subIssueNumber) => "sub:" + NumberText.Format(subIssueNumber);

    /// <summary>
    /// One failure sentence. A failure GitHub answered says what did not happen; a failure that never
    /// produced an answer says the outcome is unconfirmed, because the request may have been applied and
    /// telling a reader "nothing changed" there is how a change gets made twice.
    /// </summary>
    private static string Failure(string notDoneTemplate, GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var template = error.Kind is GitHubErrorKind.Network or GitHubErrorKind.Unknown or GitHubErrorKind.Canceled
            ? Ar.Issue.Write.Unconfirmed
            : notDoneTemplate;

        return Strings.Format(template, ErrorText.Body(error));
    }
}
