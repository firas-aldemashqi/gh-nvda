using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.App.Accessibility;

/// <summary>
/// Speaks a result without moving focus, through a UI Automation notification raised on the window.
/// NVDA reads these from Windows 10 1709 onwards and from NVDA 2018.2 onwards, which covers every
/// machine this app supports. The polite path uses All so messages queue; the assertive path uses
/// ImportantMostRecent so a burst of failures does not build a long queue.
/// </summary>
public sealed class UiAutomationAnnouncer : IAnnouncer
{
    private const string ActivityId = "ghnvda";

    private readonly Dispatcher _dispatcher;
    private readonly Func<UIElement?> _target;

    /// <summary>Creates the announcer. Call it on the UI thread; it captures that thread's dispatcher.</summary>
    public UiAutomationAnnouncer(Func<UIElement?> target)
    {
        _target = target;
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    /// <inheritdoc />
    public void Announce(string arabicText, AnnouncementPriority priority = AnnouncementPriority.Polite) =>
        Post(arabicText, priority == AnnouncementPriority.Assertive);

    /// <inheritdoc />
    public void AnnounceError(string arabicText) => Post(arabicText, assertive: true);

    private void Post(string text, bool assertive)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(() => Raise(text, assertive)));
            return;
        }

        Raise(text, assertive);
    }

    private void Raise(string text, bool assertive)
    {
        try
        {
            var element = _target();
            if (element is null)
            {
                return;
            }

            var peer = UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element);
            if (peer is null)
            {
                return;
            }

            peer.RaiseNotificationEvent(
                assertive ? AutomationNotificationKind.ActionAborted : AutomationNotificationKind.ActionCompleted,
                assertive ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.All,
                text,
                ActivityId);
        }
        catch
        {
            // An announcement that cannot be raised may not break the operation that asked for it.
        }
    }
}
