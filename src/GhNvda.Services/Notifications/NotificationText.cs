using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>
/// Every Arabic sentence a notification is read as, built in one place so it can be tested without a
/// window and so the list, the selected item, the toast and the announcements never word the same fact
/// differently.
///
/// Two rules from the catalog hold here: the row is one complete accessible name, not a set of columns
/// NVDA would read on its own, and every Latin value inside an Arabic sentence is isolated so its own
/// order is fixed. The type and the reason arrive from GitHub as fixed English words; the switch below
/// is the one place they become Arabic, and anything unrecognised says so instead of showing English.
/// </summary>
public static class NotificationText
{
    /// <summary>The accessible name of one notification row: what it is about, its type, its repository, when it arrived, and its state.</summary>
    public static string DescribeRow(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return Strings.Format(
            Ar.Notify.List.Item.A11y,
            Bidi.Isolate(notification.SubjectTitle),
            TypeName(notification.SubjectType),
            Bidi.Isolate(notification.RepositoryFullName),
            Bidi.Isolate(DateText.Format(notification.UpdatedAt)),
            StateName(notification.IsUnread));
    }

    /// <summary>The first line of the selected notification: what it is about.</summary>
    public static string TitleLine(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return Strings.Format(Ar.Notify.Detail.About, Bidi.Isolate(notification.SubjectTitle));
    }

    /// <summary>The metadata line: the repository, the type and when it arrived, each labelled.</summary>
    public static string MetadataLine(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return Strings.Format(
            Ar.Notify.Detail.Metadata,
            Bidi.Isolate(notification.RepositoryFullName),
            TypeName(notification.SubjectType),
            Bidi.Isolate(DateText.Format(notification.UpdatedAt)));
    }

    /// <summary>The state in words, as a sentence rather than a badge.</summary>
    public static string StateLine(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return notification.IsUnread ? Ar.Notify.Detail.Unread : Ar.Notify.Detail.Read;
    }

    /// <summary>Why the notification arrived, as a sentence.</summary>
    public static string ReasonLine(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return ReasonName(notification.Reason);
    }

    /// <summary>The whole selected notification, one line per fact, for the pane a reader steps through.</summary>
    public static IReadOnlyList<string> DetailLines(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return new[]
        {
            TitleLine(notification),
            MetadataLine(notification),
            StateLine(notification),
            ReasonLine(notification),
        };
    }

    /// <summary>The short state word a row carries: "unread" or "read".</summary>
    public static string StateName(bool unread) => unread ? Ar.Notify.State.Unread : Ar.Notify.State.Read;

    /// <summary>
    /// The Arabic name of a subject type. GitHub does not document the set of <c>subject.type</c> values,
    /// so the ones seen in its notification inbox are named here and anything else is reported as
    /// unknown rather than shown in English.
    /// </summary>
    public static string TypeName(string? subjectType) => subjectType switch
    {
        "Issue" => Ar.Notify.Type.Issue,
        "PullRequest" => Ar.Notify.Type.PullRequest,
        "Discussion" => Ar.Notify.Type.Discussion,
        "Commit" => Ar.Notify.Type.Commit,
        "Release" => Ar.Notify.Type.Release,
        "CheckSuite" => Ar.Notify.Type.CheckSuite,
        "WorkflowRun" => Ar.Notify.Type.WorkflowRun,
        "RepositoryInvitation" => Ar.Notify.Type.Invitation,
        "RepositoryVulnerabilityAlert" => Ar.Notify.Type.SecurityAlert,
        "RepositoryDependabotAlertsThread" => Ar.Notify.Type.SecurityAlert,
        _ => Ar.Common.Unknown,
    };

    /// <summary>
    /// The Arabic sentence for a notification reason. The sixteen values are the ones GitHub's own
    /// notifications page documents; a value that is not among them is reported as unexplained.
    /// https://docs.github.com/en/rest/activity/notifications#about-notification-reasons
    /// </summary>
    public static string ReasonName(string? reason) => reason switch
    {
        "agent_session_finished" => Ar.Notify.Reason.AgentSession,
        "approval_requested" => Ar.Notify.Reason.Approval,
        "assign" => Ar.Notify.Reason.Assign,
        "author" => Ar.Notify.Reason.Author,
        "ci_activity" => Ar.Notify.Reason.CiActivity,
        "comment" => Ar.Notify.Reason.Comment,
        "invitation" => Ar.Notify.Reason.Invitation,
        "manual" => Ar.Notify.Reason.Manual,
        "member_feature_requested" => Ar.Notify.Reason.MemberFeature,
        "mention" => Ar.Notify.Reason.Mention,
        "review_requested" => Ar.Notify.Reason.Review,
        "security_advisory_credit" => Ar.Notify.Reason.SecurityCredit,
        "security_alert" => Ar.Notify.Reason.SecurityAlert,
        "state_change" => Ar.Notify.Reason.StateChange,
        "subscribed" => Ar.Notify.Reason.Subscribed,
        "team_mention" => Ar.Notify.Reason.TeamMention,
        _ => Ar.Notify.Reason.Unknown,
    };

    /// <summary>The element id the shell restores focus to, and the id a toast activation carries.</summary>
    public static string FocusId(string id) => "notify:" + id;
}
