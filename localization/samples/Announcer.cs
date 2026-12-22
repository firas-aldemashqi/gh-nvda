using System.Windows;
using System.Windows.Automation.Peers;
using GhClient.Localization;

namespace GhClient;

/// <summary>
/// Screen reader announcements. One method, one shape, so no call site invents its own wording.
/// </summary>
public static class Announcer
{
    /// <summary>
    /// Raises a UIA notification on a host element. NVDA speaks it once and does not move focus.
    /// Use this for one-shot events (finished, failed, copied). For progress, use AnnounceProgress.
    /// </summary>
    public static void Announce(UIElement host, string message, string activityId)
    {
        var peer = UIElementAutomationPeer.FromElement(host) ?? UIElementAutomationPeer.CreatePeerForElement(host);
        peer?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.ImportantMostRecent,
            message,
            activityId);
    }

    /// <summary>
    /// Progress at a milestone only: 25, 50, 75, 100. NVDA queues the newest, so a per-tick
    /// announcement would either lag behind the download or bury the next message.
    /// </summary>
    public static void AnnounceProgress(UIElement host, int percent, string activityId)
    {
        if (percent is not (25 or 50 or 75 or 100))
        {
            return;
        }

        var peer = UIElementAutomationPeer.FromElement(host) ?? UIElementAutomationPeer.CreatePeerForElement(host);
        peer?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.MostRecent,
            Strings.Format(Ar.A11y.Announce.DownloadProgress, percent),
            activityId);
    }

    /// <summary>Completion is one sentence from one key. Never join two strings at a call site.</summary>
    public static void DownloadFinished(UIElement host, string fileName, string savedPath) =>
        Announce(host, Strings.Format(Ar.A11y.Announce.DownloadSaved, fileName, savedPath), "download");
}
