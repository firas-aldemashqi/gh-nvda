using System.Windows;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Notifications;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace GhNvda.App.Accessibility;

/// <summary>
/// Raises one Windows notification under the identity the installer registers.
///
/// What it needs from the machine, and what it does when that is missing:
///   the app identity <see cref="NotificationToast.AppUserModelId"/>, registered per user under
///   HKCU\Software\Classes\AppUserModelId, and a Start menu shortcut carrying the same id as its
///   System.AppUserModel.ID. The installer owns both; this class only reads the registration and never
///   writes a key or a shortcut.
///   When the registration is absent, <see cref="IsAvailable"/> is false, nothing is published, no dialog
///   appears and no error is shown: the in-app list stays the record, which is the behaviour the user
///   asked for.
///
/// The toast content is built in <see cref="NotificationToast"/>, in the services layer, so its shape is
/// tested on any machine. This class is the part that cannot be tested here: it is the Windows call.
/// </summary>
public sealed class WindowsToastPublisher : IToastPublisher
{
    /// <summary>How many shown toasts are kept alive, so their click and dismiss events still arrive.</summary>
    private const int MaxLive = 20;

    private readonly IAppLogger _logger;
    private readonly List<ToastNotification> _live = new();
    private ToastNotifier? _notifier;

    /// <summary>Creates the publisher and works out whether this machine can show a notification at all.</summary>
    public WindowsToastPublisher(IAppLogger logger)
    {
        _logger = logger;
        IsAvailable = RegistrationExists();

        if (!IsAvailable)
        {
            return;
        }

        try
        {
            _notifier = ToastNotificationManager.CreateToastNotifier(NotificationToast.AppUserModelId);
        }
        catch (Exception exception)
        {
            _logger.Error(NotificationOperations.Toasts, exception);
            IsAvailable = false;
        }
    }

    /// <summary>Raised with the notification id when the user activates a toast.</summary>
    public event Action<string>? Activated;

    /// <inheritdoc />
    public bool IsAvailable { get; private set; }

    /// <inheritdoc />
    public bool Publish(NotificationSummary notification)
    {
        if (!IsAvailable || _notifier is null)
        {
            return false;
        }

        try
        {
            var document = new XmlDocument();
            document.LoadXml(NotificationToast.BuildXml(notification));

            var toast = new ToastNotification(document);
            toast.Activated += OnActivated;
            toast.Dismissed += OnDismissed;
            toast.Failed += OnFailed;

            // Windows drops the events of a toast nobody holds a reference to, so the last few are kept
            // until they are activated or dismissed.
            lock (_live)
            {
                _live.Add(toast);

                while (_live.Count > MaxLive)
                {
                    _live.RemoveAt(0);
                }
            }

            _notifier.Show(toast);
            return true;
        }
        catch (Exception exception)
        {
            _logger.Error(NotificationOperations.Toasts, exception);
            return false;
        }
    }

    /// <summary>
    /// True when this user has the app identity the installer registers. Reading it is the whole check:
    /// without it Windows refuses to show a toast from this app, and the app must not pretend otherwise.
    /// </summary>
    private static bool RegistrationExists()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Classes\AppUserModelId\" + NotificationToast.AppUserModelId);

            return key is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void OnActivated(ToastNotification sender, object args)
    {
        Forget(sender);

        var id = args is ToastActivatedEventArgs activated ? NotificationToast.ReadId(activated.Arguments) : null;

        if (id is not null)
        {
            Activated?.Invoke(id);
        }
    }

    private void OnDismissed(ToastNotification sender, ToastDismissedEventArgs args) => Forget(sender);

    private void OnFailed(ToastNotification sender, ToastFailedEventArgs args)
    {
        // The log gets the fact; nothing is put on the screen, because a toast that failed is a toast the
        // in-app list still carries.
        _logger.Warning(NotificationOperations.Toasts);
        Forget(sender);
    }

    private void Forget(ToastNotification toast)
    {
        lock (_live)
        {
            _live.Remove(toast);
        }
    }
}
