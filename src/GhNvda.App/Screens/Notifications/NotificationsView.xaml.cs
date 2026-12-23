using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Notifications;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Notifications;

/// <summary>
/// The notification inbox: what arrived, from which repository, of which type, when, and whether it has
/// been read. Enter opens the thing the notification is about (an issue inside the app, anything else on
/// GitHub).
///
/// The seven filters are the ones GitHub's own inbox offers. Four of them are answered by the request
/// itself, and three (mentions, assigned, review requested) are narrowed by reason as the pages arrive,
/// because the REST list has no reason parameter. The commands act on one thread: mark read, mark done
/// (GitHub's archive), and unsubscribe. Marking a thread unread again is the one thing GitHub's API does
/// not offer, so the button is shown disabled with the reason next to it rather than hidden, and the note
/// says where it can be done.
///
/// The screen reads through the notification service and shows the states a reader has to be able to tell
/// apart: each filter, an empty filter, the demo session that has no account, and a failure.
/// </summary>
public partial class NotificationsView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<NotificationRow> _rows = new();
    private bool _ready;
    private bool _busy;

    /// <summary>Creates the screen over the composed services.</summary>
    public NotificationsView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        Localize();
        FillFilters();
        _ready = true;

        FilterCombo.SelectionChanged += (_, _) => OnFilterChanged();
        MarkOneButton.Click += (_, _) => _ = MarkSelectedReadAsync();
        MarkAllButton.Click += (_, _) => _ = MarkAllReadAsync();
        DoneButton.Click += (_, _) => _ = MarkSelectedDoneAsync();
        UnsubscribeButton.Click += (_, _) => _ = UnsubscribeSelectedAsync();
        RefreshButton.Click += (_, _) => _ = ReloadAsync();
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        ToastsCheck.Checked += (_, _) => OnToastsToggled(true);
        ToastsCheck.Unchecked += (_, _) => OnToastsToggled(false);
        NotificationList.SelectionChanged += OnSelectionChanged;
        NotificationList.KeyDown += OnListKeyDown;

        UpdateMarkButtons();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.NotificationsList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Notify.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Notify.List.Hint.Open,
        [new KeyGesture(Key.M, ModifierKeys.Control)] = Ar.Notify.MarkOne,
        [new KeyGesture(Key.M, ModifierKeys.Control | ModifierKeys.Shift)] = Ar.Notify.MarkRead,
        [new KeyGesture(Key.D, ModifierKeys.Control)] = Ar.Notify.Done,
        [new KeyGesture(Key.U, ModifierKeys.Control)] = Ar.Notify.Unsubscribe,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("notify:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(NotificationText.FocusId(_rows.Items[index].Summary.Id), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            NotificationList.SelectedIndex = index;
            NotificationList.ScrollIntoView(NotificationList.Items[index]);
            NotificationList.UpdateLayout();

            if (NotificationList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return NotificationList.Focus();
        }

        return false;
    }

    private void Localize()
    {
        TitleText.Text = Ar.Notify.Title;

        AutomationProperties.SetName(NotificationList, Ar.Notify.Title);
        AutomationProperties.SetHelpText(NotificationList, Ar.Notify.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(FilterCombo, Ar.Notify.List.Filter.Control);
        AutomationProperties.SetHelpText(FilterCombo, Ar.Notify.List.Filter.Hint);

        MarkOneButton.Content = Ar.Notify.MarkOne;
        AutomationProperties.SetName(MarkOneButton, Ar.Notify.MarkOne);

        MarkAllButton.Content = Ar.Notify.MarkRead;
        AutomationProperties.SetName(MarkAllButton, Ar.Notify.MarkRead);

        // GitHub's REST API has no call that marks a thread unread again, so this control is shown off and
        // disabled with the reason beside it instead of being offered as a button that would fail.
        MarkUnreadButton.Content = Ar.Notify.MarkUnread;
        AutomationProperties.SetName(MarkUnreadButton, Ar.Notify.MarkUnread);
        AutomationProperties.SetHelpText(MarkUnreadButton, Ar.Notify.MarkUnreadNote);
        MarkUnreadButton.IsEnabled = false;

        DoneButton.Content = Ar.Notify.Done;
        AutomationProperties.SetName(DoneButton, Ar.Notify.Done);

        UnsubscribeButton.Content = Ar.Notify.Unsubscribe;
        AutomationProperties.SetName(UnsubscribeButton, Ar.Notify.Unsubscribe);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Notify.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Notify.List.More);

        UnreadNote.Text = Ar.Notify.MarkUnreadNote;

        ToastsCheck.Content = Ar.Notify.Settings.Toasts;
        AutomationProperties.SetName(ToastsCheck, Ar.Notify.Settings.Toasts);
        AutomationProperties.SetHelpText(ToastsCheck, Ar.Notify.Settings.ToastsHelp);

        // The switch exists only where Windows can be asked to announce anything. Without the identity the
        // installer registers, the switch is shown off and disabled with the reason, instead of pretending
        // a notification was raised.
        var canAnnounce = _context.Toasts.IsAvailable;
        ToastsCheck.IsChecked = canAnnounce && _context.Settings.WindowsNotifications;
        ToastsCheck.IsEnabled = canAnnounce;
        ToastsNote.Text = Ar.Notify.Settings.Unavailable;
        ToastsNote.Visibility = canAnnounce ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FillFilters()
    {
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.Unread, Ar.Notify.List.Filter.Unread));
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.Participating, Ar.Notify.List.Filter.Participating));
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.Mentions, Ar.Notify.List.Filter.Mentions));
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.Assigned, Ar.Notify.List.Filter.Assigned));
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.ReviewRequested, Ar.Notify.List.Filter.ReviewRequested));
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.All, Ar.Notify.List.Filter.All));
        FilterCombo.Items.Add(new FilterChoice(NotificationFilter.Done, Ar.Notify.List.Filter.Done));
        FilterCombo.SelectedIndex = 0;
    }

    private NotificationFilter CurrentFilter =>
        (FilterCombo.SelectedItem as FilterChoice)?.Filter ?? NotificationFilter.Unread;

    private void OnFilterChanged()
    {
        if (!_ready || _context.IsDemoSession)
        {
            return;
        }

        _ = LoadPageAsync(reset: true, CancellationToken.None);
    }

    private Task ReloadAsync()
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, CancellationToken.None);
    }

    private async Task LoadPageAsync(bool reset, CancellationToken ct)
    {
        if (_rows.IsLoading)
        {
            return;
        }

        if (reset)
        {
            _rows.Reset();
            NotificationList.Items.Clear();
            ShowStatus(Ar.Notify.List.Loading);
        }
        else
        {
            ShowStatus(Ar.Common.LoadingMore);
        }

        _rows.IsLoading = true;
        SetBusy(true);

        try
        {
            var request = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var query = new NotificationQuery(CurrentFilter, request);

            var page = await _context.Runner
                .RunAsync(NotificationOperations.List, token => _context.Notifications.GetNotificationsAsync(query, token), ct)
                .ConfigureAwait(true);

            var rows = new List<NotificationRow>();

            foreach (var notification in page.Items)
            {
                rows.Add(new NotificationRow(notification));
            }

            var added = _rows.Append(new PagedResult<NotificationRow>(rows, page.NextCursor, page.TotalCount));

            foreach (var row in rows)
            {
                NotificationList.Items.Add(row);
            }

            if (reset)
            {
                ReportFirstPage();
            }
            else
            {
                ReportMore(added);
            }
        }
        catch (GitHubException failure)
        {
            ClearWhenReset(reset);
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Notify.List.Cancelled);
        }
        finally
        {
            _rows.IsLoading = false;
            SetBusy(false);
            MoreButton.Visibility = _rows.HasMore ? Visibility.Visible : Visibility.Collapsed;
            UpdateMarkButtons();
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            var (title, body) = EmptyState(CurrentFilter);

            ShowStatus(title + Environment.NewLine + body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(title, AnnouncementPriority.Polite));
            return;
        }

        ShowLoaded();
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    /// <summary>
    /// What an empty list says, per filter. The unread inbox and the whole inbox already had their own
    /// sentences; the five filters added here say that nothing matched instead of pretending the inbox is
    /// empty, which is a different fact.
    /// </summary>
    private static (string Title, string Body) EmptyState(NotificationFilter filter) => filter switch
    {
        NotificationFilter.Unread => (Ar.Empty.Notifications.Title, Ar.Empty.Notifications.Body),
        NotificationFilter.All => (Ar.Notify.Empty.All.Title, Ar.Notify.Empty.All.Body),
        NotificationFilter.Done => (Ar.Notify.Empty.Done.Title, Ar.Notify.Empty.Done.Body),
        _ => (Ar.Notify.Empty.Filter.Title, Ar.Notify.Empty.Filter.Body),
    };

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowLoaded();
            return;
        }

        ShowStatus(Strings.Format(Ar.Notify.List.LoadedMore, added));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.LoadedMore, added), AnnouncementPriority.Polite));
    }

    /// <summary>What was loaded, and how much of it is still unread, so the count is heard without the list being counted by hand.</summary>
    private void ShowLoaded()
    {
        var unread = 0;

        foreach (var row in _rows.Items)
        {
            if (row.Summary.IsUnread)
            {
                unread++;
            }
        }

        ShowStatus(
            Strings.Format(Ar.Notify.List.Loaded, _rows.Items.Count)
            + Environment.NewLine
            + Strings.Format(Ar.Notify.Unread, unread));
    }

    private void ClearWhenReset(bool reset)
    {
        if (!reset)
        {
            return;
        }

        _rows.Reset();
        _rows.IsLoading = true;
        NotificationList.Items.Clear();
    }

    private void ShowDemoState()
    {
        _rows.Reset();
        NotificationList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        FilterCombo.IsEnabled = false;
        MarkOneButton.IsEnabled = false;
        MarkAllButton.IsEnabled = false;
        DoneButton.IsEnabled = false;
        UnsubscribeButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NotificationList.SelectedItem is not NotificationRow row)
        {
            UpdateMarkButtons();
            return;
        }

        ShowSelected(row);
        UpdateMarkButtons();
        _context.RecordFocus(NotificationText.FocusId(row.Summary.Id));
    }

    /// <summary>The selected notification as four labelled lines: what it is about, its metadata, its state and why it arrived.</summary>
    private void ShowSelected(NotificationRow row)
    {
        ShowStatus(string.Join(Environment.NewLine, NotificationText.DetailLines(row.Summary)));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || NotificationList.SelectedItem is not NotificationRow row)
        {
            return;
        }

        e.Handled = true;
        _ = OpenAsync(row);
    }

    /// <summary>
    /// Opening a notification opens the thing it is about: an issue inside the app, anything else on
    /// github.com. Opening it is also what marks it read on GitHub's own inbox, so this does the same.
    /// A mark that fails does not stop the open, and it does not open a dialog over it either: the row
    /// keeps saying it is unread, which is then the truth.
    /// </summary>
    private async Task OpenAsync(NotificationRow row)
    {
        var target = NotificationTargets.Resolve(row.Summary);

        if (target.Kind == NotificationTargetKind.None)
        {
            ShowStatus(Ar.Notify.Open.NoLink);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Notify.Open.NoLink, AnnouncementPriority.Polite));
            return;
        }

        if (row.Summary.IsUnread)
        {
            await TryMarkReadAsync(row).ConfigureAwait(true);
        }

        if (target.Kind == NotificationTargetKind.Issue)
        {
            var parameter = new IssueDetailParameter(target.Owner, target.Name, target.Number);
            var entry = new NavigationEntry(ScreenIds.IssueDetail, ShellRegionId.Detail, Ar.Issue.View.Title, parameter);
            await _context.Navigate(entry).ConfigureAwait(true);
            return;
        }

        await OpenInBrowserAsync(target.Url).ConfigureAwait(true);
    }

    private async Task OpenInBrowserAsync(string url)
    {
        try
        {
            await _context.Runner
                .RunAsync(
                    NotificationOperations.Open,
                    _ =>
                    {
                        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                        return Task.CompletedTask;
                    },
                    CancellationToken.None)
                .ConfigureAwait(true);

            ShowStatus(Ar.Notify.Open.Browser);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Notify.Open.Browser, AnnouncementPriority.Polite));
        }
        catch (Exception)
        {
            // The runner has already written the failure to the log. The screen says what the reader needs:
            // that the browser did not open, not why.
            ShowStatus(Ar.Notify.Open.Failed);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Notify.Open.Failed, AnnouncementPriority.Assertive));
        }
    }

    private async Task MarkSelectedReadAsync()
    {
        if (NotificationList.SelectedItem is not NotificationRow row || !row.Summary.IsUnread || _busy)
        {
            return;
        }

        await MarkReadAsync(row).ConfigureAwait(true);
    }

    private async Task MarkReadAsync(NotificationRow row)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);

        try
        {
            await _context.Runner
                .RunAsync(NotificationOperations.Read, token => _context.Notifications.MarkReadAsync(row.Summary.Id, token), CancellationToken.None)
                .ConfigureAwait(true);

            _context.Logger.Info(NotificationOperations.Read, LogMessages.MarkedRead, 1);
            ApplyRead(row);

            // Under the unread filter the row stays visible until the next load, because a row that
            // disappears under the reader is worse than a row that says it was read.
            var text = CurrentFilter == NotificationFilter.Unread ? Ar.Notify.Read.Kept : Ar.Notify.Read.Done;
            ShowStatus(text);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            SetBusy(false);
            UpdateMarkButtons();
        }
    }

    /// <summary>Marks one notification read as part of opening it, and says nothing when it fails.</summary>
    private async Task TryMarkReadAsync(NotificationRow row)
    {
        try
        {
            await _context.Runner
                .RunAsync(NotificationOperations.Read, token => _context.Notifications.MarkReadAsync(row.Summary.Id, token), CancellationToken.None)
                .ConfigureAwait(true);

            ApplyRead(row);
        }
        catch (Exception)
        {
            // Logged by the runner. Opening still goes ahead: the notification is what the user asked for.
        }
    }

    /// <summary>
    /// Marks the selected notification done, which is GitHub's own archive: the thread leaves the inbox
    /// and is listed only under the Done filter. The row is taken out of this list afterwards, because a
    /// row that stayed would say the inbox still holds it.
    /// </summary>
    private async Task MarkSelectedDoneAsync()
    {
        if (_busy || NotificationList.SelectedItem is not NotificationRow row)
        {
            return;
        }

        SetBusy(true);

        try
        {
            await _context.Runner
                .RunAsync(NotificationOperations.Done, token => _context.Notifications.MarkDoneAsync(row.Summary.Id, token), CancellationToken.None)
                .ConfigureAwait(true);

            _context.Logger.Info(NotificationOperations.Done, LogMessages.MarkedDone, 1);

            var index = NotificationList.Items.IndexOf(row);

            if (index >= 0)
            {
                NotificationList.Items.RemoveAt(index);
            }

            ShowStatus(Ar.Notify.DoneMarked);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Notify.DoneMarked, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = Strings.Format(Ar.Notify.Error.Done, ErrorText.Body(failure.Error));
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            SetBusy(false);
            UpdateMarkButtons();
        }
    }

    /// <summary>
    /// Unsubscribes from the selected thread, after a question that names the thread and its repository:
    /// it stops the notifications for that conversation, which is a change a reader has to agree to.
    /// </summary>
    private async Task UnsubscribeSelectedAsync()
    {
        if (_busy || NotificationList.SelectedItem is not NotificationRow row)
        {
            return;
        }

        var question = Strings.Format(
            Ar.Notify.UnsubscribeConfirmBody,
            Bidi.Isolate(row.Summary.SubjectTitle),
            Bidi.Isolate(row.Summary.RepositoryFullName));

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Notify.UnsubscribeConfirm,
            question,
            Ar.Notify.Unsubscribe);

        if (!confirmed)
        {
            UnsubscribeButton.Focus();
            return;
        }

        SetBusy(true);

        try
        {
            await _context.Runner
                .RunAsync(NotificationOperations.Unsubscribe, token => _context.Notifications.UnsubscribeAsync(row.Summary.Id, token), CancellationToken.None)
                .ConfigureAwait(true);

            _context.Logger.Info(NotificationOperations.Unsubscribe, LogMessages.Unsubscribed, row.Summary.SubjectTitle);
            ShowStatus(Ar.Notify.Unsubscribed);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Notify.Unsubscribed, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = Strings.Format(Ar.Notify.Error.Unsubscribe, ErrorText.Body(failure.Error));
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            SetBusy(false);
            UpdateMarkButtons();
        }
    }

    private async Task MarkAllReadAsync()
    {
        if (_busy)
        {
            return;
        }

        var unread = new List<NotificationRow>();

        foreach (var row in _rows.Items)
        {
            if (row.Summary.IsUnread)
            {
                unread.Add(row);
            }
        }

        if (unread.Count == 0)
        {
            ShowStatus(Ar.Notify.Read.None);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Notify.Read.None, AnnouncementPriority.Polite));
            return;
        }

        SetBusy(true);

        try
        {
            await _context.Runner
                .RunAsync(NotificationOperations.Read, token => _context.Notifications.MarkAllReadAsync(token), CancellationToken.None)
                .ConfigureAwait(true);

            foreach (var row in unread)
            {
                row.Summary = row.Summary with { IsUnread = false };
            }

            _context.Logger.Info(NotificationOperations.Read, LogMessages.MarkedRead, unread.Count);
            RebuildRows();

            var text = Strings.Format(Ar.Notify.Read.AllDone, unread.Count);
            ShowStatus(text);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            SetBusy(false);
            UpdateMarkButtons();
        }
    }

    /// <summary>
    /// Repaints one row after its state changed. The row object is the list item, so the item is taken out
    /// and put back: that is what makes the list re-read the sentence, and the selection and the focus are
    /// put back afterwards so the reader does not lose their place.
    /// </summary>
    private void ApplyRead(NotificationRow row)
    {
        row.Summary = row.Summary with { IsUnread = false };

        var index = NotificationList.Items.IndexOf(row);

        if (index < 0)
        {
            return;
        }

        var hadFocus = NotificationList.IsKeyboardFocusWithin;

        NotificationList.Items.RemoveAt(index);
        NotificationList.Items.Insert(index, row);
        NotificationList.SelectedIndex = index;
        NotificationList.UpdateLayout();

        if (hadFocus && NotificationList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
        {
            item.Focus();
        }

        if (NotificationList.SelectedItem is NotificationRow selected)
        {
            ShowSelected(selected);
        }
    }

    /// <summary>Repaints every row, keeping the selected index, for the one command that changes all of them.</summary>
    private void RebuildRows()
    {
        var selected = NotificationList.SelectedIndex;
        var hadFocus = NotificationList.IsKeyboardFocusWithin;

        NotificationList.Items.Clear();

        foreach (var row in _rows.Items)
        {
            NotificationList.Items.Add(row);
        }

        if (selected >= 0 && selected < NotificationList.Items.Count)
        {
            NotificationList.SelectedIndex = selected;
            NotificationList.UpdateLayout();

            if (hadFocus && NotificationList.ItemContainerGenerator.ContainerFromIndex(selected) is ListBoxItem item)
            {
                item.Focus();
            }
        }
    }

    private void OnToastsToggled(bool enabled)
    {
        if (!_ready || _context.IsDemoSession)
        {
            return;
        }

        _ = SaveToastSwitchAsync(enabled);
    }

    private async Task SaveToastSwitchAsync(bool enabled)
    {
        try
        {
            await _context.Runner
                .RunAsync(
                    NotificationOperations.Toasts,
                    async token =>
                    {
                        await _context.Settings.SetWindowsNotificationsAsync(enabled, token).ConfigureAwait(true);
                        _context.Logger.Info(NotificationOperations.Toasts, enabled ? LogMessages.ToastsOn : LogMessages.ToastsOff);
                    },
                    CancellationToken.None)
                .ConfigureAwait(true);

            var text = enabled ? Ar.Notify.Settings.On : Ar.Notify.Settings.Off;
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _context.Logger.Error(NotificationOperations.Toasts, exception);
        }
    }

    /// <summary>
    /// Which commands can act on the current selection: read on an unread row, done and unsubscribe on any
    /// row, and mark-all while anything in the loaded list is unread.
    /// </summary>
    private void UpdateMarkButtons()
    {
        var selected = NotificationList.SelectedItem as NotificationRow;
        var hasUnread = false;

        foreach (var row in _rows.Items)
        {
            if (row.Summary.IsUnread)
            {
                hasUnread = true;
                break;
            }
        }

        MarkOneButton.IsEnabled = !_busy && selected is { IsUnread: true };
        MarkAllButton.IsEnabled = !_busy && hasUnread;
        DoneButton.IsEnabled = !_busy && selected is not null;
        UnsubscribeButton.IsEnabled = !_busy && selected is not null;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        FilterCombo.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        MarkOneButton.IsEnabled = false;
        MarkAllButton.IsEnabled = false;
        DoneButton.IsEnabled = false;
        UnsubscribeButton.IsEnabled = false;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var control = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

        if (e.Key == Key.R && control)
        {
            e.Handled = true;
            _ = ReloadAsync();
            return;
        }

        if (e.Key == Key.M && control)
        {
            e.Handled = true;

            if (shift)
            {
                _ = MarkAllReadAsync();
            }
            else
            {
                _ = MarkSelectedReadAsync();
            }

            return;
        }

        if (e.Key == Key.D && control)
        {
            e.Handled = true;
            _ = MarkSelectedDoneAsync();
            return;
        }

        if (e.Key == Key.U && control)
        {
            e.Handled = true;
            _ = UnsubscribeSelectedAsync();
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private sealed record FilterChoice(NotificationFilter Filter, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class NotificationRow
    {
        public NotificationRow(NotificationSummary summary) => Summary = summary;

        public NotificationSummary Summary { get; set; }

        public bool IsUnread => Summary.IsUnread;

        public override string ToString() => NotificationText.DescribeRow(Summary);
    }
}
