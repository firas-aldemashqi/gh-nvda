using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>Which notifications the list asks GitHub for.</summary>
public enum NotificationFilter
{
    /// <summary>Only the ones the account has not read: GitHub's own default inbox.</summary>
    Unread,

    /// <summary>Read and unread together, so the read ones can be looked at again.</summary>
    All,
}

/// <summary>One page of the notification list: which filter, and which page.</summary>
public sealed record NotificationQuery(NotificationFilter Filter, PagedRequest Request)
{
    /// <summary>The first page under one filter.</summary>
    public static NotificationQuery FirstPage(NotificationFilter filter) => new(filter, PagedRequest.First);
}

/// <summary>
/// The notification surface the screen and the background poll both read. It lives in the services
/// layer, not in the frozen contracts, for the same reason <c>IIssueService</c> does: this work package
/// owns the domain, and nothing in <c>GhNvda.Contracts</c> had to change shape to carry it.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// One page of notifications, most recently updated first. GitHub reports no total for this list,
    /// so <see cref="PagedResult{T}.TotalCount"/> is zero and the caller counts what it loaded.
    /// </summary>
    Task<PagedResult<NotificationSummary>> GetNotificationsAsync(NotificationQuery query, CancellationToken ct);

    /// <summary>Marks one notification as read. GitHub answers with no body.</summary>
    Task MarkReadAsync(string id, CancellationToken ct);

    /// <summary>Marks every notification as read, which is what GitHub's "mark all" does.</summary>
    Task MarkAllReadAsync(CancellationToken ct);
}
