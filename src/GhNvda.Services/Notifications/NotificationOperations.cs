using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Notifications;

/// <summary>
/// The operation ids the notification screen and the Windows-notification poll log under. The value is
/// what the log file stores, so it never changes once shipped; the Arabic name is in the catalog under
/// the matching Log.Operation key. The ids are the contracts' constants, so a log entry written by the
/// screen and one written by the background poll cannot name the same operation two different ways.
/// </summary>
public static class NotificationOperations
{
    /// <summary>Loading the list of notifications.</summary>
    public const string List = LogOperations.NotificationList;

    /// <summary>Marking one notification, or every notification, as read.</summary>
    public const string Read = LogOperations.NotificationRead;

    /// <summary>Opening the thing a notification is about.</summary>
    public const string Open = LogOperations.NotificationOpen;

    /// <summary>The Windows notifications: the background poll and the switch that turns it on and off.</summary>
    public const string Toasts = LogOperations.NotificationToasts;

    /// <summary>Marking one notification done, which is GitHub's own archive.</summary>
    public const string Done = LogOperations.NotifyDone;

    /// <summary>Unsubscribing from one notification's thread.</summary>
    public const string Unsubscribe = LogOperations.NotifyUnsubscribe;
}
