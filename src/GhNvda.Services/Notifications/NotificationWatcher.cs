using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>
/// Watches the account's unread notifications in the background and raises one Windows notification for
/// each one that is new, so a reader hears about it without opening the app's list.
///
/// The rules it keeps, which are the whole point of it:
///   one toast per new notification, and never twice for the same one, because the ids are remembered
///   across runs and not only in memory;
///   nothing at all for a notification that is already read, or that the first poll found on disk;
///   the first poll of a new account records what is there and announces none of it, so installing the
///   app does not fire fifty toasts at once;
///   nothing happens while the switch is off or while this machine has no registered app identity, so
///   the in-app list stays the record and no failure is shown to the user.
///
/// The polling interval is deliberately slow. GitHub asks clients to respect its own poll interval for
/// this endpoint (the X-Poll-Interval header, sixty seconds in its example) and the app only needs to be
/// current to the minute, not to the second.
/// </summary>
public sealed class NotificationWatcher
{
    /// <summary>How often the unread list is checked while the app is open.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

    private readonly INotificationService _service;
    private readonly INotificationSeenStore _store;
    private readonly IToastPublisher _publisher;
    private readonly IAppLogger _logger;
    private readonly Func<bool> _enabled;
    private readonly TimeSpan _interval;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    private CancellationTokenSource? _cancellation;
    private Task? _loop;
    private string? _account;
    private SeenNotifications _seen = new();

    /// <summary>Creates the watcher over the services it reads and the switch that turns it on.</summary>
    public NotificationWatcher(
        INotificationService service,
        INotificationSeenStore store,
        IToastPublisher publisher,
        IAppLogger logger,
        Func<bool> enabled,
        TimeSpan? interval = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _service = service;
        _store = store;
        _publisher = publisher;
        _logger = logger;
        _enabled = enabled;
        _interval = interval ?? DefaultInterval;
        _delay = delay ?? ((wait, token) => Task.Delay(wait, token));
    }

    /// <summary>True while the background loop is running.</summary>
    public bool IsRunning => _loop is not null;

    /// <summary>True when this machine can show a Windows notification at all.</summary>
    public bool CanAnnounce => _publisher.IsAvailable;

    /// <summary>
    /// Reads the state of one account and remembers which account it belongs to. Separate from
    /// <see cref="StartAsync"/> so the poll can be driven on its own, which is how it is tested.
    /// </summary>
    public async Task LoadAsync(string account, CancellationToken ct)
    {
        _account = account;

        try
        {
            _seen = await _store.LoadAsync(account, ct).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // A state file that cannot be read must not stop the app: the next poll records and moves on.
            _logger.Error(NotificationOperations.Toasts, exception);
            _seen = new SeenNotifications();
        }
    }

    /// <summary>Starts watching one account. Calling it twice is a no-op.</summary>
    public async Task StartAsync(string account, CancellationToken ct)
    {
        if (_loop is not null)
        {
            return;
        }

        await LoadAsync(account, ct).ConfigureAwait(false);

        _cancellation = new CancellationTokenSource();
        _loop = RunAsync(_cancellation.Token);
    }

    /// <summary>Stops the loop. The work in flight is abandoned, which is what closing the app means.</summary>
    public void Stop()
    {
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
        _loop = null;
    }

    /// <summary>
    /// One poll: reads the unread page, announces what is new, and remembers it. Returns how many
    /// notifications were announced. This is the whole behaviour, so it is the part the tests drive.
    /// </summary>
    public async Task<int> PollOnceAsync(CancellationToken ct)
    {
        if (_account is null || !_publisher.IsAvailable || !_enabled())
        {
            return 0;
        }

        var page = await _service
            .GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.Unread), ct)
            .ConfigureAwait(false);

        var firstPoll = !_seen.HasPolledBefore;
        var announced = 0;

        foreach (var notification in page.Items)
        {
            if (!notification.IsUnread || _seen.IsKnown(notification.Id))
            {
                continue;
            }

            _seen.Remember(notification.Id);

            if (firstPoll)
            {
                continue;
            }

            if (_publisher.Publish(notification))
            {
                announced++;
            }
        }

        _seen.HasPolledBefore = true;

        try
        {
            await _store.SaveAsync(_account, _seen, ct).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.Error(NotificationOperations.Toasts, exception);
        }

        if (announced > 0)
        {
            _logger.Info(NotificationOperations.Toasts, LogMessages.ToastsRaised, announced);
        }

        return announced;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PollOnceAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (GitHubException failure)
            {
                // A poll that fails is not a dialog: the in-app list is still the record, and the next
                // poll tries again. The failure is in the log where the reader can find it.
                _logger.Error(NotificationOperations.Toasts, failure.Error);
            }
            catch (Exception exception)
            {
                _logger.Error(NotificationOperations.Toasts, exception);
            }

            try
            {
                await _delay(_interval, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
