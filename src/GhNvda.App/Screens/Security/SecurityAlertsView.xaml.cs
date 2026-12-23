using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Paging;
using GhNvda.Services.Security;

namespace GhNvda.App.Screens.Security;

/// <summary>
/// The security alerts of one repository: Dependabot's vulnerable dependencies, code scanning's results and
/// secret scanning's findings, one list at a time, open ones or every state.
///
/// The three endpoints need the <c>security_events</c> scope, which the app already asks for, and answer
/// 403 or 404 when the repository does not have the feature or the account cannot see it. The screen says
/// that in Arabic: an empty list is a fact, and a missing permission is a different one.
///
/// A secret scanning alert never shows the secret itself: the service does not read that member, so there
/// is nothing on this screen, in the log or in a spoken sentence that could leak it.
/// </summary>
public partial class SecurityAlertsView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly SecurityParameter? _repository;
    private readonly PagingState<SecurityAlert> _rows = new();
    private bool _ready;

    /// <summary>Creates the screen for one repository, or for no repository when the parameter is null.</summary>
    public SecurityAlertsView(ScreenContext context, SecurityParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Security.Title;
        RepositoryLineText.Text = repository is null ? string.Empty : Strings.Format(Ar.Issue.List.Repository, Bidi.Isolate(repository.FullName));

        AutomationProperties.SetName(AlertList, Ar.Security.Title);
        AutomationProperties.SetHelpText(AlertList, Ar.Security.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(KindCombo, Ar.Security.Kind.Control);
        AutomationProperties.SetName(StateCombo, Ar.Security.List.Filter.State);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Security.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Security.List.More);

        FillChoices();
        _ready = true;

        KindCombo.SelectionChanged += (_, _) => OnQueryChanged();
        StateCombo.SelectionChanged += (_, _) => OnQueryChanged();
        RefreshButton.Click += (_, _) => _ = ReloadAsync();
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        AlertList.SelectionChanged += OnSelectionChanged;
        AlertList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.SecurityAlerts;

    /// <inheritdoc />
    public string AccessibleName => Ar.Security.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Security.List.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        if (_repository is null)
        {
            ShowNoRepository();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("alert:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(SecurityText.FocusId(_rows.Items[index].Kind, _rows.Items[index].Number), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            AlertList.SelectedIndex = index;
            AlertList.ScrollIntoView(AlertList.Items[index]);
            AlertList.UpdateLayout();

            if (AlertList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return AlertList.Focus();
        }

        return false;
    }

    private void FillChoices()
    {
        KindCombo.Items.Add(new KindChoice(SecurityAlertKind.Dependabot, SecurityText.KindName(SecurityAlertKind.Dependabot)));
        KindCombo.Items.Add(new KindChoice(SecurityAlertKind.CodeScanning, SecurityText.KindName(SecurityAlertKind.CodeScanning)));
        KindCombo.Items.Add(new KindChoice(SecurityAlertKind.SecretScanning, SecurityText.KindName(SecurityAlertKind.SecretScanning)));
        KindCombo.SelectedIndex = 0;

        StateCombo.Items.Add(new StateChoice(SecurityStateFilter.Open, Ar.Security.List.Filter.Open));
        StateCombo.Items.Add(new StateChoice(SecurityStateFilter.All, Ar.Security.List.Filter.All));
        StateCombo.SelectedIndex = 0;
    }

    private SecurityAlertKind CurrentKind =>
        (KindCombo.SelectedItem as KindChoice)?.Kind ?? SecurityAlertKind.Dependabot;

    private SecurityStateFilter CurrentState =>
        (StateCombo.SelectedItem as StateChoice)?.State ?? SecurityStateFilter.Open;

    private void OnQueryChanged()
    {
        if (!_ready || _context.IsDemoSession || _repository is null)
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

        if (_repository is null)
        {
            ShowNoRepository();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, CancellationToken.None);
    }

    private async Task LoadPageAsync(bool reset, CancellationToken ct)
    {
        if (_repository is null || _rows.IsLoading)
        {
            return;
        }

        if (reset)
        {
            _rows.Reset();
            AlertList.Items.Clear();
            ShowStatus(Ar.Security.List.Loading);
        }
        else
        {
            ShowStatus(Ar.Common.LoadingMore);
        }

        _rows.IsLoading = true;
        MoreButton.IsEnabled = false;

        try
        {
            var request = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var query = new SecurityQuery(CurrentKind, CurrentState, request);

            var page = await _context.Runner
                .RunAsync(
                    SecurityOperations.Alerts,
                    token => _context.Security.GetAlertsAsync(_repository.Owner, _repository.Name, query, token),
                    ct)
                .ConfigureAwait(true);

            var added = _rows.Append(page);

            foreach (var alert in page.Items)
            {
                AlertList.Items.Add(new AlertRow(alert));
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
        catch (GitHubException failure) when (failure.Error.Kind is GitHubErrorKind.NotFound or GitHubErrorKind.Permission)
        {
            ClearWhenReset(reset);
            ShowStatus(Ar.Security.List.Unavailable);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.List.Unavailable, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ClearWhenReset(reset);
            ShowStatus(Ar.Error.NotImplemented.Body);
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
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _rows.IsLoading = false;
            MoreButton.IsEnabled = true;
            MoreButton.Visibility = _rows.HasMore ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            var text = Ar.Security.List.Empty.Title + Environment.NewLine + Ar.Security.List.Empty.Body;
            ShowStatus(text);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.List.Empty.Title, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(SecurityText.Loaded(CurrentKind, _rows.Items.Count));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(SecurityText.Loaded(CurrentKind, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.A11y.Announce.LoadedMore, added));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.LoadedMore, added), AnnouncementPriority.Polite));
    }

    private void ClearWhenReset(bool reset)
    {
        if (!reset)
        {
            return;
        }

        _rows.Reset();
        _rows.IsLoading = true;
        AlertList.Items.Clear();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AlertList.SelectedItem is not AlertRow row)
        {
            return;
        }

        ShowStatus(string.Join(Environment.NewLine, SecurityText.DetailLines(row.Alert)));
        _context.RecordFocus(SecurityText.FocusId(row.Alert.Kind, row.Alert.Number));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || AlertList.SelectedItem is not AlertRow row)
        {
            return;
        }

        e.Handled = true;
        OpenAlert(row.Alert);
    }

    /// <summary>
    /// Opens the alert on github.com, which is where its full detail and its dismissal live. An alert
    /// GitHub sent without an address says so instead of opening something else.
    /// </summary>
    private void OpenAlert(SecurityAlert alert)
    {
        if (string.IsNullOrWhiteSpace(alert.HtmlUrl))
        {
            ShowStatus(Ar.Security.OpenNoLink);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.OpenNoLink, AnnouncementPriority.Polite));
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(alert.HtmlUrl) { UseShellExecute = true });
            ShowStatus(Ar.Security.OpenBrowser);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.OpenBrowser, AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _context.Logger.Error(SecurityOperations.Alerts, exception);
            ShowStatus(Ar.Security.OpenFailed);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.OpenFailed, AnnouncementPriority.Assertive));
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.R || (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
        {
            return;
        }

        e.Handled = true;
        _ = ReloadAsync();
    }

    private void ShowNoRepository()
    {
        _rows.Reset();
        AlertList.Items.Clear();
        KindCombo.IsEnabled = false;
        StateCombo.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Security.List.NoRepository);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.List.NoRepository, AnnouncementPriority.Polite));
    }

    private void ShowDemoState()
    {
        _rows.Reset();
        AlertList.Items.Clear();
        KindCombo.IsEnabled = false;
        StateCombo.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Security.Demo);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Security.Demo, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private sealed record KindChoice(SecurityAlertKind Kind, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record StateChoice(SecurityStateFilter State, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>One alert row: the kind and the number as its title, where it is underneath, and the spoken sentence.</summary>
    private sealed class AlertRow
    {
        private readonly string _spoken;

        public AlertRow(SecurityAlert alert)
        {
            Alert = alert;
            _spoken = SecurityText.DescribeRow(alert);
            Title = SecurityText.KindName(alert.Kind) + " " + Bidi.Isolate(NumberText.Format(alert.Number)) + ": " + Bidi.Isolate(alert.Title);
            Metadata = string.Join(
                Ar.Common.List.Separator + " ",
                new[]
                {
                    SecurityText.SeverityName(alert.Severity),
                    SecurityText.StateName(alert.State),
                    alert.Detail,
                }.Where(value => !string.IsNullOrWhiteSpace(value)));
            Badges = Array.Empty<string>();
            Spoken = _spoken;
        }

        public SecurityAlert Alert { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => _spoken;
    }
}
