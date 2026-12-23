using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Organizations;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Organizations;

/// <summary>
/// The organizations the signed-in account belongs to. Enter on a row opens that organization's own
/// screen, which is where its facts and its repositories are.
///
/// The list needs the scope the app already asks for: <c>GET /user/orgs</c> answers 403 without
/// <c>read:org</c> or <c>user</c>, so a token that predates those scopes fails with a permission error,
/// which this screen says in Arabic instead of showing an empty list.
/// </summary>
public partial class OrganizationListView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<OrganizationSummary> _rows = new();

    /// <summary>Creates the screen over the composed services.</summary>
    public OrganizationListView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        TitleText.Text = Ar.Org.List.Title;
        AutomationProperties.SetName(OrganizationList, Ar.Org.List.Title);
        AutomationProperties.SetHelpText(OrganizationList, Ar.Org.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        MoreButton.Content = Ar.Org.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Org.List.More);

        OrganizationList.SelectionChanged += OnSelectionChanged;
        OrganizationList.KeyDown += OnListKeyDown;
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.OrganizationsList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Org.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Org.List.Hint.Open,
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
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("org:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(OrganizationText.FocusId(_rows.Items[index]), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            OrganizationList.SelectedIndex = index;
            OrganizationList.ScrollIntoView(OrganizationList.Items[index]);
            OrganizationList.UpdateLayout();

            if (OrganizationList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return OrganizationList.Focus();
        }

        return false;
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
            OrganizationList.Items.Clear();
            ShowStatus(Ar.Org.List.Loading);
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

            var page = await _context.Runner
                .RunAsync(OrganizationOperations.List, token => _context.Organizations.GetOrganizationsAsync(request, token), ct)
                .ConfigureAwait(true);

            var added = _rows.Append(page);

            foreach (var organization in page.Items)
            {
                OrganizationList.Items.Add(new OrganizationRow(organization));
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
        catch (GitHubException failure) when (failure.Error.Kind is GitHubErrorKind.Permission or GitHubErrorKind.NotFound)
        {
            ClearWhenReset(reset);
            var message = Ar.Org.List.Scope + Environment.NewLine + ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Polite));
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
            ShowStatus(Ar.Org.List.Empty.Title + Environment.NewLine + Ar.Org.List.Empty.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Org.List.Empty.Title, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(OrganizationText.Loaded(_rows.Items.Count));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(OrganizationText.Loaded(_rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Org.List.LoadedMore, added));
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
        OrganizationList.Items.Clear();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (OrganizationList.SelectedItem is not OrganizationRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(OrganizationText.FocusId(row.Organization));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || OrganizationList.SelectedItem is not OrganizationRow row)
        {
            return;
        }

        e.Handled = true;
        Open(row.Organization);
    }

    private void Open(OrganizationSummary organization)
    {
        var entry = new NavigationEntry(
            ScreenIds.OrganizationDetail,
            ShellRegionId.Detail,
            OrganizationText.Heading(organization.Login),
            new OrganizationParameter(organization.Login));

        _ = _context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.R || (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
        {
            return;
        }

        e.Handled = true;

        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return;
        }

        _ = LoadPageAsync(reset: true, CancellationToken.None);
    }

    /// <summary>
    /// The demo session has no GitHub account, so the list says so in Arabic and stays empty. Nothing is
    /// requested, so nothing fails, and no dialog lands on top of the shell.
    /// </summary>
    private void ShowDemoState()
    {
        _rows.Reset();
        OrganizationList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One organization row: its login as the title, its description underneath, its login as the spoken name.</summary>
    private sealed class OrganizationRow
    {
        private readonly string _spoken;

        public OrganizationRow(OrganizationSummary organization)
        {
            Organization = organization;
            _spoken = OrganizationText.DescribeRow(organization);
            Title = Bidi.Isolate(organization.Login);
            Metadata = string.IsNullOrWhiteSpace(organization.Description)
                ? Ar.Org.NoDescription
                : organization.Description!;
            Badges = Array.Empty<string>();
            Spoken = _spoken;
        }

        public OrganizationSummary Organization { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => _spoken;
    }
}
