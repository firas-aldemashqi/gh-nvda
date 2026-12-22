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
using GhNvda.Services.Repositories;

namespace GhNvda.App.Screens.Repositories;

/// <summary>
/// The repository list. It reads through the repository service, never through HTTP, pages with the
/// cursor the service returns, and shows an empty account, a missing service and a real failure as three
/// different Arabic states. Enter on a row opens that repository's issues.
/// </summary>
public partial class RepositoriesView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<RepositorySummary> _rows = new();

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
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(RepositoryText.FocusId(row.Summary));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RepositoryList.SelectedItem is not RepositoryRow row)
        {
            return;
        }

        e.Handled = true;
        OpenIssues(row.Summary);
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
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class RepositoryRow
    {
        public RepositoryRow(RepositorySummary summary) => Summary = summary;

        public RepositorySummary Summary { get; }

        public override string ToString() => RepositoryText.Describe(Summary);
    }
}
