using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// What the new-issue form offers: the labels the repository defines and the accounts that can be
/// assigned to an issue in it. Both lists come from GitHub, so the form never asks a blind user to type
/// a label or a login from memory and never invents a name the repository would reject.
/// </summary>
public sealed record IssueComposerOptions(
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees)
{
    /// <summary>An empty set of choices, for a repository that defines no labels and has no assignees.</summary>
    public static IssueComposerOptions Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>());
}

/// <summary>
/// One new issue as the form holds it before anything is sent. The title is the only required part,
/// which is GitHub's own rule; the body may be empty, and no label and no assignee is a valid choice.
/// The record carries the values as the user typed them, so the confirmation step can show exactly what
/// will be created and a failure can leave the form untouched.
/// </summary>
public sealed record NewIssueDraft(
    string Title,
    string? Body,
    IReadOnlyList<string> Labels,
    string? Assignee)
{
    /// <summary>True when the draft has no title, which is the one thing that stops it being sent.</summary>
    public bool IsMissingTitle => string.IsNullOrWhiteSpace(Title);
}

/// <summary>
/// What GitHub reports after an issue was created: its number and address, and the labels and assignees
/// it actually carries. The last two are read back on purpose: GitHub silently drops labels and
/// assignees when the account has no push access to the repository, so the difference between what was
/// asked for and what was applied is a fact the screen has to be able to say out loud.
/// https://docs.github.com/en/rest/issues/issues#create-an-issue
/// </summary>
public sealed record CreatedIssue(
    int Number,
    string HtmlUrl,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees);

/// <summary>What GitHub reports after a comment was created: its database id, and the address it lives at.</summary>
public sealed record CreatedComment(long Id, string HtmlUrl);
