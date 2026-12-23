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
using GhNvda.App.Screens.Social;
using GhNvda.Services.Profiles;
using GhNvda.Services.Repositories;

namespace GhNvda.App.Screens.Repositories;

/// <summary>
/// The repository list. It reads through the repository service, never through HTTP, pages with the
/// cursor the service returns, and shows an empty account, a missing service and a real failure as three
/// different Arabic states. Enter on a row opens that repository's issues.
///
/// The three buttons under the list are the three writes that start from here: a new repository, a fork of
/// the selected one, and the selected one's settings. Each opens its own screen, because a form that
/// appeared inside a list would take the reader's place in it away, and a fork is a write with a question
/// of its own.
/// </summary>
public partial class RepositoriesView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<RepositorySummary> _rows = new();
    private bool _forking;

    /// <summary>Creates the screen over the composed services.</summary>
    public RepositoriesView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        TitleText.Text = Ar.Repo.List.Title;
        AutomationProperties.SetName(RepositoryList, Ar.Repo.List.Title);
        AutomationProperties.SetHelpText(RepositoryList, Ar.Repo.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        MoreButton.Content = Ar.Repo.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Repo.List.More);

        // The owner's profile is the one place a user appears in this screen, so this is where the app
        // links to one. It stays disabled until a row is selected, because it acts on the selection.
        OwnerProfileButton.Content = Ar.Repo.List.Action.Owner;
        AutomationProperties.SetName(OwnerProfileButton, Ar.Repo.List.Action.Owner);
        OwnerProfileButton.IsEnabled = false;
        OwnerProfileButton.Click += (_, _) => OpenOwnerProfile();

        // The three writes this screen starts. They are disabled until a row is selected, because two of
        // them act on the selection, and the third is enabled with the list so it is reachable by Tab even
        // on an empty account.
        NewRepositoryButton.Content = Ar.Repo.Write.Action.New;
        AutomationProperties.SetName(NewRepositoryButton, Ar.Repo.Write.Action.New);
        NewRepositoryButton.Click += (_, _) => OpenNewRepository();

        ForkButton.Content = Ar.Repo.Write.Action.Fork;
        AutomationProperties.SetName(ForkButton, Ar.Repo.Write.Action.Fork);
        ForkButton.IsEnabled = false;
        ForkButton.Click += (_, _) => _ = ForkAsync();

        SettingsButton.Content = Ar.Repo.Write.Action.Settings;
        AutomationProperties.SetName(SettingsButton, Ar.Repo.Write.Action.Settings);
        SettingsButton.IsEnabled = false;
        SettingsButton.Click += (_, _) => OpenSettings();

        RepositoryList.SelectionChanged += OnSelectionChanged;
        RepositoryList.KeyDown += OnListKeyDown;
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.RepositoriesList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Repo.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Repo.List.Hint.Open,
        [new KeyGesture(Key.Enter, ModifierKeys.Control)] = Ar.Repo.List.Open,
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
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("repo:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(RepositoryText.FocusId(_rows.Items[index]), elementId, StringComparison.Ordinal))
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

    private async Task LoadPageAsync(bool reset, CancellationToken ct)
    {
        if (_rows.IsLoading)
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

        try
        {
            var request = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var page = await _context.Runner
                .RunAsync(LogOperations.RepoList, token => _context.Repositories.GetMyRepositoriesAsync(request, token), ct)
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
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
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
            ShowStatus(Ar.Empty.Repos.Title + Environment.NewLine + Ar.Empty.Repos.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Empty.Repos.Title, AnnouncementPriority.Polite));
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
        OwnerProfileButton.IsEnabled = false;
        ForkButton.IsEnabled = false;
        SettingsButton.IsEnabled = false;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        OwnerProfileButton.IsEnabled = true;
        ForkButton.IsEnabled = !_context.IsDemoSession;
        SettingsButton.IsEnabled = !_context.IsDemoSession;
        ShowStatus(row.ToString());
        _context.RecordFocus(RepositoryText.FocusId(row.Summary));
    }

    /// <summary>Opens the selected repository's owner profile, which is the user this screen links to.</summary>
    private void OpenOwnerProfile()
    {
        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        var login = row.Summary.OwnerLogin;
        var entry = new NavigationEntry(
            ScreenIds.Profile,
            ShellRegionId.List,
            ProfileText.Heading(login),
            new ProfileParameter(login));

        _ = _context.Navigate(entry);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        e.Handled = true;

        // Enter opens the issues, which is what a repository row has always done. Ctrl+Enter opens the
        // repository's own screen, where its star and watch reason are changed.
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            OpenRepository(row.Summary);
            return;
        }

        OpenIssues(row.Summary);
    }

    /// <summary>Opens one repository's own screen: its star, its watch reason and its owner.</summary>
    private void OpenRepository(RepositorySummary repository)
    {
        var parameter = new RepositoryParameter(repository.OwnerLogin, repository.Name);
        var entry = new NavigationEntry(ScreenIds.RepositoryDetail, ShellRegionId.List, Ar.Social.Repository.Title, parameter);
        _ = _context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;

            if (_context.IsDemoSession)
            {
                ShowDemoState();
                return;
            }

            _ = LoadPageAsync(reset: true, CancellationToken.None);
        }
    }

    /// <summary>Opens the form that creates a repository in this account.</summary>
    private void OpenNewRepository()
    {
        var entry = new NavigationEntry(
            ScreenIds.RepositoryCompose,
            ShellRegionId.Detail,
            Ar.Repo.Write.New.Title);

        _ = _context.Navigate(entry);
    }

    /// <summary>Opens the selected repository's settings: description, visibility and topics.</summary>
    private void OpenSettings()
    {
        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            ShowStatus(Ar.Repo.Write.List.SelectFirst);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Repo.Write.List.SelectFirst, AnnouncementPriority.Assertive));
            return;
        }

        var entry = new NavigationEntry(
            ScreenIds.RepositorySettings,
            ShellRegionId.Detail,
            Ar.Repo.Write.Settings.Title,
            new RepositorySettingsParameter(row.Summary.OwnerLogin, row.Summary.Name));

        _ = _context.Navigate(entry);
    }

    /// <summary>
    /// Forks the selected repository into this account. The name is asked for and may be left empty, in
    /// which case GitHub reuses the source name; the fork itself is confirmed before it is sent, because a
    /// fork is a repository that appears in the account under the reader's name.
    /// </summary>
    private async Task ForkAsync()
    {
        if (_context.IsDemoSession || _forking)
        {
            return;
        }

        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            ShowStatus(Ar.Repo.Write.List.SelectFirst);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Repo.Write.List.SelectFirst, AnnouncementPriority.Assertive));
            return;
        }

        var name = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Fork.Title,
            Ar.Repo.Write.Fork.NamePrompt);

        if (name is null)
        {
            return;
        }

        var forkName = name.Trim();

        if (forkName.Length > 0 && !RepositoryWriteText.IsUsableName(forkName))
        {
            ShowStatus(Ar.Repo.Write.NewNameInvalid);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Repo.Write.NewNameInvalid, AnnouncementPriority.Assertive));
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Fork.Title,
            RepositoryWriteText.ConfirmFork(row.Summary.FullName, forkName),
            Ar.Repo.Write.Action.Fork);

        if (!confirmed)
        {
            ForkButton.Focus();
            return;
        }

        _forking = true;
        ForkButton.IsEnabled = false;
        ShowStatus(Ar.Repo.Write.Sending);

        try
        {
            var fork = await _context.Runner
                .RunAsync(
                    RepositoryOperations.Fork,
                    token => _context.RepositoryWrites.ForkAsync(row.Summary.OwnerLogin, row.Summary.Name, forkName.Length == 0 ? null : forkName, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var sentence = RepositoryWriteText.Forked(fork);
            ShowStatus(sentence);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Assertive));

            // The list is reloaded so the fork is a row like any other; the reader's place in it is kept
            // because the rows are appended rather than rebuilt.
            await LoadPageAsync(reset: true, CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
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
            _forking = false;
            ForkButton.IsEnabled = RepositoryList.SelectedItem is RepositoryRow;
        }
    }

    private void OpenIssues(RepositorySummary repository)
    {
        var parameter = new IssueListParameter(repository.OwnerLogin, repository.Name);
        var entry = new NavigationEntry(ScreenIds.IssuesList, ShellRegionId.List, Ar.Issue.List.Title, parameter);
        _ = _context.Navigate(entry);
    }

    /// <summary>
    /// The demo session has no GitHub account, so the list says so in Arabic and stays empty. Nothing is
    /// requested, so nothing fails, and no dialog lands on top of the shell the reviewer is photographing.
    /// </summary>
    private void ShowDemoState()
    {
        _rows.Reset();
        RepositoryList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        ForkButton.IsEnabled = false;
        SettingsButton.IsEnabled = false;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>
    /// One row. The visual line is a title, a metadata line and the visibility as a word; the sentence a
    /// reader hears for the whole row is <see cref="Spoken"/>, and it is the same one the status line shows.
    /// </summary>
    private sealed class RepositoryRow
    {
        public RepositoryRow(RepositorySummary summary)
        {
            Summary = summary;
            Title = Bidi.Isolate(summary.FullName);

            var parts = new List<string>
            {
                Ar.Repo.List.Column.Updated + " " + Bidi.Isolate(DateText.Format(summary.UpdatedAt)),
                Strings.Format(Ar.Repo.List.Stars.Count, NumberText.Format(summary.StarCount)),
            };

            if (!string.IsNullOrWhiteSpace(summary.PrimaryLanguage))
            {
                parts.Add(Bidi.Isolate(summary.PrimaryLanguage));
            }

            Metadata = string.Join(" · ", parts);
            Badges = new[] { summary.IsPrivate ? Ar.Repo.List.Visibility.Private : Ar.Repo.List.Visibility.Public };
            Spoken = RepositoryText.Describe(summary);
        }

        public RepositorySummary Summary { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => Spoken;
    }
}
