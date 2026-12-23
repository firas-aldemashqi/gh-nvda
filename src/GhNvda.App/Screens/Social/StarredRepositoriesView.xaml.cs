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
using GhNvda.Services.Social;

namespace GhNvda.App.Screens.Social;

/// <summary>
/// The repositories the signed-in account has starred, most recently starred first. Enter on a row opens
/// that repository's screen, which is where the star and the watch reason are changed.
///
/// GitHub truncates this connection for an account with many stars, and says so in the reply. The screen
/// repeats that in Arabic instead of letting a reader believe the list is complete.
/// </summary>
public partial class StarredRepositoriesView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<StarredRepository> _rows = new();

    private bool _truncatedByGitHub;

    /// <summary>Creates the screen over the composed services.</summary>
    public StarredRepositoriesView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        TitleText.Text = Ar.Social.Starred.Title;
        AutomationProperties.SetName(StarredList, Ar.Social.Starred.Title);
        AutomationProperties.SetHelpText(StarredList, Ar.Social.Starred.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        MoreButton.Content = Ar.Social.Starred.More;
        AutomationProperties.SetName(MoreButton, Ar.Social.Starred.More);

        StarredList.SelectionChanged += OnSelectionChanged;
        StarredList.KeyDown += OnListKeyDown;
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.StarredList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Social.Starred.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Social.Starred.Hint.Open,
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
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("starred:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(SocialText.StarredFocusId(_rows.Items[index]), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            StarredList.SelectedIndex = index;
            StarredList.ScrollIntoView(StarredList.Items[index]);
            StarredList.UpdateLayout();

            if (StarredList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return StarredList.Focus();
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
            StarredList.Items.Clear();
            _truncatedByGitHub = false;
            ShowStatus(Ar.Social.Starred.Loading);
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
                .RunAsync(SocialOperations.StarredList, token => _context.Social.GetStarredRepositoriesAsync(request, token), ct)
                .ConfigureAwait(true);

            var added = _rows.Append(page.AsPage());
            _truncatedByGitHub = page.TruncatedByGitHub;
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

    private void AppendRows(IReadOnlyList<StarredRepository> repositories)
    {
        foreach (var repository in repositories)
        {
            StarredList.Items.Add(new StarredRow(repository));
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            ShowStatus(Ar.Social.Starred.Empty.Title + Environment.NewLine + Ar.Social.Starred.Empty.Body);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Social.Starred.Empty.Title, AnnouncementPriority.Polite));
            return;
        }

        var lines = new List<string> { Strings.Format(Ar.Social.Starred.Loaded, _rows.Items.Count) };

        if (_truncatedByGitHub)
        {
            lines.Add(Strings.Format(Ar.Social.Starred.Truncated, _rows.Items.Count));
        }

        ShowStatus(string.Join(Environment.NewLine, lines));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Social.Starred.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Social.Starred.LoadedMore, added));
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
        StarredList.Items.Clear();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StarredList.SelectedItem is not StarredRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(SocialText.StarredFocusId(row.Repository));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || StarredList.SelectedItem is not StarredRow row)
        {
            return;
        }

        e.Handled = true;
        OpenRepository(row.Repository);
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

    private void OpenRepository(StarredRepository repository)
    {
        var parameter = new RepositoryParameter(repository.OwnerLogin, repository.Name);
        var entry = new NavigationEntry(
            ScreenIds.RepositoryDetail,
            ShellRegionId.List,
            Ar.Social.Repository.Title,
            parameter);
        _ = _context.Navigate(entry);
    }

    /// <summary>
    /// The demo session has no GitHub account, so the list says so in Arabic and stays empty. Nothing is
    /// requested, so nothing fails, and no dialog lands on top of the shell.
    /// </summary>
    private void ShowDemoState()
    {
        _rows.Reset();
        StarredList.Items.Clear();
        _truncatedByGitHub = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class StarredRow
    {
        public StarredRow(StarredRepository repository) => Repository = repository;

        public StarredRepository Repository { get; }

        public override string ToString() => SocialText.DescribeStarred(Repository);
    }
}
