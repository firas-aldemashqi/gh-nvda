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
using GhNvda.Services.Paging;
using GhNvda.Services.Profiles;
using GhNvda.Services.Repositories;

namespace GhNvda.App.Screens.Profiles;

/// <summary>
/// One profile: the name, the login, the bio and the four counts as one row each, then the account's
/// repositories, either the ones it owns or the ones it starred, chosen with two radio buttons.
/// The screen reads through the profile service, never through HTTP, and keeps three states apart:
/// loading, empty and failed. A failed load shows its Arabic sentence, announces it assertively and
/// leaves no fact row behind, so it can never be mistaken for a profile that is simply empty.
/// </summary>
public partial class ProfileView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly ProfileParameter? _parameter;
    private readonly PagingState<RepositorySummary> _rows = new();

    private UserProfile? _profile;
    private ProfileScope _scope = ProfileScope.Owned;
    private bool _ready;

    /// <summary>Creates the screen for one profile, or for the signed-in account when the parameter is null.</summary>
    public ProfileView(ScreenContext context, ProfileParameter? parameter)
    {
        _context = context;
        _parameter = parameter;

        InitializeComponent();

        TitleText.Text = ProfileText.Heading(parameter?.Login);
        AutomationProperties.SetName(FactList, Ar.Profile.View.Facts);
        AutomationProperties.SetName(RepositoryList, Ar.Repo.List.Title);
        AutomationProperties.SetHelpText(RepositoryList, Ar.Repo.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        OwnedScope.Content = Ar.Profile.View.Scope.Owned;
        AutomationProperties.SetName(OwnedScope, Ar.Profile.View.Scope.Owned);
        StarredScope.Content = Ar.Profile.View.Scope.Starred;
        AutomationProperties.SetName(StarredScope, Ar.Profile.View.Scope.Starred);

        // The default scope is set before the handlers are attached, so opening the screen does not
        // look like the user pressed it.
        OwnedScope.IsChecked = true;

        MoreButton.Content = Ar.Repo.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Repo.List.More);

        OwnedScope.Checked += (_, _) => OnScopeChecked(ProfileScope.Owned);
        StarredScope.Checked += (_, _) => OnScopeChecked(ProfileScope.Starred);

        RepositoryList.SelectionChanged += OnRepositorySelected;
        RepositoryList.KeyDown += OnRepositoryKeyDown;
        MoreButton.Click += (_, _) => _ = LoadRepositoriesAsync(reset: false, CancellationToken.None);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.Profile;

    /// <inheritdoc />
    public string AccessibleName => Ar.Profile.View.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Repo.List.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        _ready = true;

        if (_context.IsDemoSession)
        {
            ShowState(Ar.App.Demo.SignedOut, assertive: false);
            return Task.CompletedTask;
        }

        return LoadProfileAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId))
        {
            return false;
        }

        if (string.Equals(elementId, ProfileText.FactsFocusId, StringComparison.Ordinal))
        {
            return FactList.Focus();
        }

        if (!elementId.StartsWith("repo:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(ProfileText.RepositoryFocusId(_rows.Items[index]), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            RepositoryList.SelectedIndex = index;
            RepositoryList.ScrollIntoView(RepositoryList.Items[index]);
            RepositoryList.UpdateLayout();

            if (RepositoryList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return RepositoryList.Focus();
        }

        return false;
    }

    private async Task LoadProfileAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Profile.View.Loading);
        FactList.Items.Clear();
        RepositoryList.Items.Clear();
        _rows.Reset();
        MoreButton.Visibility = Visibility.Collapsed;
        SetScopeEnabled(false);
        _profile = null;

        try
        {
            var profile = await _context.Runner
                .RunAsync(LogOperations.Profile, token => _context.Profiles.GetProfileAsync(_parameter?.Login, token), ct)
                .ConfigureAwait(true);

            if (profile is null)
            {
                ShowState(Ar.Profile.View.Error.NotFound, assertive: true);
                return;
            }

            Fill(profile);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowState(Ar.Profile.View.Error.NotFound, assertive: true);
            return;
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ShowState(Ar.Error.NotImplemented.Body, assertive: false);
            return;
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowState(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            return;
        }
        catch (OperationCanceledException)
        {
            ShowState(Ar.Device.Cancelled, assertive: false);
            return;
        }

        await LoadRepositoriesAsync(reset: true, ct).ConfigureAwait(true);
    }

    private void Fill(UserProfile profile)
    {
        _profile = profile;

        TitleText.Text = ProfileText.Heading(profile.Login);

        FactList.Items.Clear();

        // A fact is a plain string: the list item's name is then exactly that sentence, with no
        // wrapper type and nothing for the reader to hear around it.
        foreach (var line in ProfileText.FactLines(profile))
        {
            FactList.Items.Add(line);
        }

        SetScopeEnabled(true);
        OwnedScope.IsChecked = _scope == ProfileScope.Owned;
        StarredScope.IsChecked = _scope == ProfileScope.Starred;

        ShowStatus(Ar.Profile.View.Loaded);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Profile.View.Loaded, AnnouncementPriority.Polite));
    }

    private async Task LoadRepositoriesAsync(bool reset, CancellationToken ct)
    {
        if (_profile is null || _rows.IsLoading)
        {
            return;
        }

        if (reset)
        {
            _rows.Reset();
            RepositoryList.Items.Clear();
            ShowStatus(Ar.Repo.List.Loading);
        }
        else
        {
            ShowStatus(Ar.Common.LoadingMore);
        }

        _rows.IsLoading = true;
        MoreButton.IsEnabled = false;

        var login = _profile.Login;
        var scope = _scope;

        try
        {
            var request = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var page = await _context.Runner
                .RunAsync(
                    LogOperations.ProfileRepos,
                    token => scope == ProfileScope.Starred
                        ? _context.Profiles.GetStarredRepositoriesAsync(login, request, token)
                        : _context.Profiles.GetOwnedRepositoriesAsync(login, request, token),
                    ct)
                .ConfigureAwait(true);

            var added = _rows.Append(page);
            AppendRows(page.Items);

            if (reset)
            {
                ReportFirstPage();
            }
            else
            {
                ReportMore(added);
            }
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ClearWhenReset(reset);
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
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

    private void AppendRows(IReadOnlyList<RepositorySummary> repositories)
    {
        foreach (var repository in repositories)
        {
            RepositoryList.Items.Add(new RepositoryRow(repository));
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            ShowStatus(Ar.Empty.Profile.Repos);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Empty.Profile.Repos, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(Strings.Format(Ar.Repo.List.Loaded, _rows.Items.Count));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Repo.List.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Repo.List.LoadedMore, added));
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
        RepositoryList.Items.Clear();
    }

    private void OnScopeChecked(ProfileScope scope)
    {
        if (_scope == scope)
        {
            return;
        }

        _scope = scope;

        if (!_ready || _profile is null)
        {
            return;
        }

        _ = LoadRepositoriesAsync(reset: true, CancellationToken.None);
    }

    private void OnRepositorySelected(object sender, SelectionChangedEventArgs e)
    {
        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(ProfileText.RepositoryFocusId(row.Summary));
    }

    private void OnRepositoryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        e.Handled = true;

        var parameter = new IssueListParameter(row.Summary.OwnerLogin, row.Summary.Name);
        var entry = new NavigationEntry(ScreenIds.IssuesList, ShellRegionId.List, Ar.Issue.List.Title, parameter);
        _ = _context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;

            if (_context.IsDemoSession)
            {
                ShowState(Ar.App.Demo.SignedOut, assertive: false);
                return;
            }

            _ = LoadProfileAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// One state with no facts behind it: a failure, a profile that does not exist, the demo session, or
    /// a cancellation. The rows are cleared first, so nothing that looks like a fact survives, and the
    /// one Arabic sentence goes to the status line and to the reader.
    /// </summary>
    private void ShowState(string text, bool assertive)
    {
        _profile = null;
        _rows.Reset();
        FactList.Items.Clear();
        RepositoryList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        SetScopeEnabled(false);
        ShowStatus(text);
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));
    }

    private void SetScopeEnabled(bool enabled)
    {
        OwnedScope.IsEnabled = enabled;
        StarredScope.IsEnabled = enabled;
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One repository row. The same sentence the repository list uses, so a repository reads alike everywhere.</summary>
    private sealed class RepositoryRow
    {
        public RepositoryRow(RepositorySummary summary) => Summary = summary;

        public RepositorySummary Summary { get; }

        public override string ToString() => RepositoryText.Describe(Summary);
    }
}
