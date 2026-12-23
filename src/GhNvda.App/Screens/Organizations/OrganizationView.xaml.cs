using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Screens.Social;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Organizations;
using GhNvda.Services.Paging;
using GhNvda.Services.Repositories;

namespace GhNvda.App.Screens.Organizations;

/// <summary>
/// One organization: what GitHub reports about it, one labelled line per fact, and its repositories.
///
/// The screen shows three states a reader has to tell apart: an organization that loaded, one this account
/// cannot see (404), and one whose repositories are empty because GitHub only lists the public ones for an
/// account without access. Nothing here invents a member count: the count is the one the organization
/// endpoint reports, and a field GitHub did not send says so.
/// </summary>
public partial class OrganizationView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly OrganizationParameter _organization;
    private readonly PagingState<RepositorySummary> _repositories = new();

    /// <summary>Creates the screen for one organization.</summary>
    public OrganizationView(ScreenContext context, OrganizationParameter organization)
    {
        _context = context;
        _organization = organization;

        InitializeComponent();

        HeadingText.Text = OrganizationText.Heading(organization.Login);
        AutomationProperties.SetName(MetadataPane, Ar.Org.Detail.Title);
        AutomationProperties.SetName(RepositoryList, Ar.Org.Detail.Repositories);
        AutomationProperties.SetHelpText(RepositoryList, Ar.Org.Detail.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RepositoriesHeading.Text = Ar.Org.Detail.Repositories;

        OpenOnGitHubButton.Content = Ar.Org.Detail.Open;
        AutomationProperties.SetName(OpenOnGitHubButton, Ar.Org.Detail.Open);

        MoreButton.Content = Ar.Org.Detail.More;
        AutomationProperties.SetName(MoreButton, Ar.Org.Detail.More);

        OpenOnGitHubButton.Click += (_, _) => OpenOnGitHub();
        MoreButton.Click += (_, _) => _ = LoadRepositoriesAsync(reset: false, CancellationToken.None);
        RepositoryList.SelectionChanged += OnRepositorySelected;
        RepositoryList.KeyDown += OnRepositoryKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.OrganizationDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Org.Detail.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Org.Detail.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadAsync(ct, announce: true);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        switch (elementId)
        {
            case "org.meta":
                return MetadataPane.Focus();

            case "org.repositories":
                return RepositoryList.Focus();
        }

        return false;
    }

    private async Task LoadAsync(CancellationToken ct, bool announce)
    {
        MetadataPane.SetReadableText(Ar.Org.Detail.Loading);
        RepositoryList.Items.Clear();
        _repositories.Reset();
        OpenOnGitHubButton.IsEnabled = false;

        try
        {
            var detail = await _context.Runner
                .RunAsync(OrganizationOperations.Detail, token => _context.Organizations.GetOrganizationAsync(_organization.Login, token), ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowNotFound();
                return;
            }

            MetadataPane.SetReadableText(string.Join(Environment.NewLine, OrganizationText.DetailLines(detail)));
            OpenOnGitHubButton.IsEnabled = true;

            if (announce)
            {
                AnnouncementRequested?.Invoke(
                    this,
                    new AnnouncementRequest(OrganizationText.Heading(detail.Login), AnnouncementPriority.Polite));
            }

            await LoadRepositoriesAsync(reset: true, ct).ConfigureAwait(true);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private async Task LoadRepositoriesAsync(bool reset, CancellationToken ct)
    {
        if (_repositories.IsLoading)
        {
            return;
        }

        if (reset)
        {
            _repositories.Reset();
            RepositoryList.Items.Clear();
        }

        _repositories.IsLoading = true;
        MoreButton.IsEnabled = false;

        try
        {
            var request = reset || _repositories.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _repositories.NextCursor);

            var page = await _context.Runner
                .RunAsync(
                    OrganizationOperations.Detail,
                    token => _context.Organizations.GetRepositoriesAsync(_organization.Login, request, token),
                    ct)
                .ConfigureAwait(true);

            _repositories.Append(page);

            foreach (var repository in page.Items)
            {
                RepositoryList.Items.Add(new RepositoryRow(repository));
            }

            if (_repositories.Items.Count == 0)
            {
                ShowStatus(Ar.Org.Detail.RepositoriesEmpty);
            }
            else
            {
                ShowStatus(OrganizationText.RepositoriesLoaded(_repositories.Items.Count));
            }
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _repositories.IsLoading = false;
            MoreButton.IsEnabled = true;
            MoreButton.Visibility = _repositories.HasMore ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Org.Detail.NotFound);
        ShowStatus(Ar.Org.Detail.NotFound);
        OpenOnGitHubButton.IsEnabled = false;
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Org.Detail.NotFound, AnnouncementPriority.Assertive));
    }

    /// <summary>
    /// Opens the organization on github.com. The address is the one GitHub documents for an organization,
    /// built from the login the screen already holds, and the browser is the only place the rest of its
    /// settings live.
    /// </summary>
    private void OpenOnGitHub()
    {
        var url = "https://github.com/" + Uri.EscapeDataString(_organization.Login);

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            ShowStatus(Ar.Org.Detail.OpenBrowser);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Org.Detail.OpenBrowser, AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _context.Logger.Error(OrganizationOperations.Detail, exception);
            ShowStatus(Ar.Org.Detail.OpenFailed);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Org.Detail.OpenFailed, AnnouncementPriority.Assertive));
        }
    }

    private void OnRepositorySelected(object sender, SelectionChangedEventArgs e)
    {
        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(RepositoryText.FocusId(row.Repository));
    }

    private void OnRepositoryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        e.Handled = true;

        var entry = new NavigationEntry(
            ScreenIds.RepositoryDetail,
            ShellRegionId.List,
            Ar.Social.Repository.Title,
            new RepositoryParameter(row.Repository.OwnerLogin, row.Repository.Name));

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

        _ = LoadAsync(CancellationToken.None, announce: true);
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        RepositoryList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        OpenOnGitHubButton.IsEnabled = false;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One repository row of an organization: the same sentence the repository list uses.</summary>
    private sealed class RepositoryRow
    {
        private readonly string _spoken;

        public RepositoryRow(RepositorySummary repository)
        {
            Repository = repository;
            _spoken = RepositoryText.Describe(repository);
            Title = Bidi.Isolate(repository.FullName);
            Metadata = repository.Description ?? string.Empty;
            Badges = Array.Empty<string>();
            Spoken = _spoken;
        }

        public RepositorySummary Repository { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => _spoken;
    }
}
