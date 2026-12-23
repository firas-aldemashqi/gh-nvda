using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Gists;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Gists;

/// <summary>
/// The signed-in account's gists: the list, paging, the new-gist action, and Enter to open one.
///
/// A gist belongs to the account rather than to a repository, so this screen needs no repository and never
/// says there is none. The hint under the list states what the section shows, because "your gists" is a
/// different set from the gists of the people you follow, which GitHub also has endpoints for.
/// </summary>
public partial class GistListView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<GistSummary> _rows = new();

    /// <summary>Creates the list of the account's gists.</summary>
    public GistListView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        TitleText.Text = Ar.Gist.List.Title;
        ScopeText.Text = Ar.Gist.List.Scope;
        HintText.Text = Ar.Gist.List.Hint.Open;

        AutomationProperties.SetName(GistList, Ar.Gist.List.Title);
        AutomationProperties.SetHelpText(GistList, Ar.Gist.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        NewGistButton.Content = Ar.Gist.List.New;
        AutomationProperties.SetName(NewGistButton, Ar.Gist.List.New);
        AutomationProperties.SetHelpText(NewGistButton, Ar.Gist.List.NewHint);

        MoreButton.Content = Ar.Gist.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Gist.List.More);

        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        NewGistButton.Click += (_, _) => OpenComposer();
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        GistList.SelectionChanged += OnSelectionChanged;
        GistList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.GistsList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Gist.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.N, ModifierKeys.Control)] = Ar.Gist.List.New,
        [new KeyGesture(Key.Enter)] = Ar.Gist.List.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            // A demo shell has no token, so every request would fail. The screen says there is no account
            // instead of asking GitHub for a list that cannot come.
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("gist:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(GistText.FocusId(_rows.Items[index].Id), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            GistList.SelectedIndex = index;
            GistList.ScrollIntoView(GistList.Items[index]);
            GistList.UpdateLayout();

            if (GistList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return GistList.Focus();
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
            GistList.Items.Clear();
            ShowStatus(Ar.Gist.List.Loading);
        }
        else
        {
            ShowStatus(Ar.Common.LoadingMore);
        }

        _rows.IsLoading = true;
        MoreButton.IsEnabled = false;

        try
        {
            var page = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var result = await _context.Runner
                .RunAsync(
                    GistOperations.List,
                    token => _context.Gists.GetGistsAsync(page, token),
                    ct)
                .ConfigureAwait(true);

            var added = _rows.Append(result);

            foreach (var gist in result.Items)
            {
                GistList.Items.Add(new GistRow(gist));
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
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ClearWhenReset(reset);
            ShowStatus(Ar.Error.NotImplemented.Body);
            Announce(Ar.Error.NotImplemented.Body);
        }
        catch (GitHubException failure)
        {
            ClearWhenReset(reset);
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnounceAssertive(message);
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
            var empty = Ar.Empty.Gists.Title + Environment.NewLine + Ar.Empty.Gists.Body;
            ShowStatus(empty);
            Announce(Ar.Empty.Gists.Title);
            return;
        }

        ShowStatus(Strings.Format(Ar.Gist.List.Loaded, _rows.Items.Count));
        Announce(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Gist.List.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Gist.List.LoadedMore, added));
        Announce(Strings.Format(Ar.A11y.Announce.LoadedMore, added));
    }

    private void ClearWhenReset(bool reset)
    {
        if (!reset)
        {
            return;
        }

        _rows.Reset();
        _rows.IsLoading = true;
        GistList.Items.Clear();
    }

    private void ShowDemoState()
    {
        RefreshButton.IsEnabled = false;
        NewGistButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        HintText.Text = Ar.Gist.List.Demo;
        ShowStatus(Ar.Gist.List.Demo);
        Announce(Ar.Gist.List.Demo);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GistList.SelectedItem is not GistRow row)
        {
            return;
        }

        ShowStatus(row.Spoken);
        _context.RecordFocus(GistText.FocusId(row.Gist.Id));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || GistList.SelectedItem is not GistRow row)
        {
            return;
        }

        e.Handled = true;

        var entry = new NavigationEntry(
            ScreenIds.GistDetail,
            ShellRegionId.Detail,
            Ar.Gist.View.Title,
            new GistDetailParameter(row.Gist.Id));

        _ = _context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadPageAsync(reset: true, CancellationToken.None);
            return;
        }

        if (e.Key == Key.N && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            OpenComposer();
        }
    }

    /// <summary>
    /// Opens the new-gist form in the detail region. Opening it is a deliberate step of its own: nothing is
    /// created here, and the list keeps its pages and its selection while the form is open.
    /// </summary>
    private void OpenComposer()
    {
        if (_context.IsDemoSession)
        {
            return;
        }

        var entry = new NavigationEntry(
            ScreenIds.GistCompose,
            ShellRegionId.Detail,
            Ar.Gist.Compose.Title,
            GistComposeParameter.New);

        _ = _context.Navigate(entry);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>
    /// One row: the description, or the sentence that says it has none, then whether it is public, how many
    /// files it holds and when it last changed. All of it is words.
    /// </summary>
    private sealed class GistRow
    {
        public GistRow(GistSummary gist)
        {
            Gist = gist;

            Title = Bidi.Isolate(GistText.RowTitle(gist));

            Metadata = string.Join(
                " · ",
                Strings.Format(Ar.Gist.List.Item.Updated, Bidi.Isolate(DateText.Format(gist.UpdatedAt))),
                Bidi.Isolate(gist.Id));

            Badges = GistText.Badges(gist);
            Spoken = GistText.DescribeRow(gist);
        }

        public GistSummary Gist { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }
    }
}
