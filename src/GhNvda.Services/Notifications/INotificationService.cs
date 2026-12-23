using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>
/// Which notifications the list asks GitHub for.
///
/// Three of these are answered by GitHub itself: <see cref="Unread"/> is its own default inbox,
/// <see cref="All"/> asks for read and unread together with <c>all=true</c>, <see cref="Participating"/>
/// asks with <c>participating=true</c>, and <see cref="Done"/> asks for the ones marked done with
/// <c>all=true&amp;is_done=true</c>. The other three are the reason filters GitHub's own inbox offers and
/// its REST endpoint does not: a mention, an assignment and a review request are each a
/// <c>reason</c> value on a thread, so those pages are narrowed by
/// <see cref="NotificationFilters.Matches"/> as they arrive.
/// https://docs.github.com/en/rest/activity/notifications#list-notifications-for-the-authenticated-user
/// </summary>
public enum NotificationFilter
{
    /// <summary>Only the ones the account has not read: GitHub's own default inbox.</summary>
    Unread,

    /// <summary>Read and unread together, so the read ones can be looked at again.</summary>
    All,

    /// <summary>Only the threads the account takes part in or was mentioned in.</summary>
    Participating,

    /// <summary>The threads that mention the account, by <c>@login</c> or through a team.</summary>
    Mentions,

    /// <summary>The threads the account was assigned to.</summary>
    Assigned,

    /// <summary>The pull requests the account was asked to review.</summary>
    ReviewRequested,

    /// <summary>The threads marked done: GitHub's archive, which its own inbox calls Done.</summary>
    Done,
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

    /// <summary>
    /// Marks one notification as done, which is GitHub's own "Done" in the notification inbox: the
    /// thread leaves the inbox and is listed only under <see cref="NotificationFilter.Done"/>.
    /// https://docs.github.com/en/rest/activity/notifications#mark-a-thread-as-done
    /// </summary>
    Task MarkDoneAsync(string id, CancellationToken ct);

    /// <summary>
    /// Stops the account receiving notifications for one thread: GitHub's "unsubscribe", which is a
    /// deleted thread subscription. A mention or a new comment subscribes the account again, which is
    /// GitHub's own rule and what the screen says.
    /// https://docs.github.com/en/rest/activity/notifications#delete-a-thread-subscription
    /// </summary>
    Task UnsubscribeAsync(string id, CancellationToken ct);
}
