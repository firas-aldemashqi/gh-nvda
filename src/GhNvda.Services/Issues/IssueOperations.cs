using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Issues;

/// <summary>
/// The operation ids the issue screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// The ids themselves are the contracts' constants, so a log entry written by a screen and one written
/// by the shell cannot name the same operation two different ways.
///
/// Each write has its own id. A failure while creating an issue and a failure while commenting are two
/// different problems for the person reading the log, and the log reader shows the Arabic name of each.
/// </summary>
public static class IssueOperations
{
    /// <summary>Loading the issue list.</summary>
    public const string List = LogOperations.IssueList;

    /// <summary>Loading one issue with its comments.</summary>
    public const string Detail = LogOperations.IssueDetail;

    /// <summary>Loading the new-issue form's labels and assignable accounts.</summary>
    public const string Compose = LogOperations.IssueCompose;

    /// <summary>Creating one issue.</summary>
    public const string Create = LogOperations.IssueCreate;

    /// <summary>Adding one comment to an issue.</summary>
    public const string Comment = LogOperations.IssueComment;

    /// <summary>Editing one of the account's own comments.</summary>
    public const string CommentEdit = LogOperations.IssueCommentEdit;

    /// <summary>Closing or reopening one issue.</summary>
    public const string State = LogOperations.IssueState;

    /// <summary>Editing an issue's title, description, labels or assignees.</summary>
    public const string Edit = LogOperations.IssueEdit;

    /// <summary>Adding or removing one sub-issue.</summary>
    public const string SubIssue = LogOperations.IssueSubIssue;
}
