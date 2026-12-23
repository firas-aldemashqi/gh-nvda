using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Screens.Code;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Paging;
using GhNvda.Services.Search;

namespace GhNvda.App.Screens.Search;

/// <summary>
/// The results of one search, from the one field in the shell's top bar: repositories, issues, pull
/// requests or code, one kind at a time, as rows that open in the screens that already show them.
///
/// What the screen is careful about, in the order a reader meets it:
///   - nothing is requested while typing. A search runs when the user runs it: Enter in the field, the
///     run button, or the same search again from the top bar.
///   - it can be stopped. Escape or the cancel button stops the request in flight and says so.
///   - the kind is chosen with the keyboard (the list is a control in the tab order, and Ctrl with 1 to
///     4 picks one), and changing it never spends a request on its own.
///   - a failure never empties the list. The rows that were on screen stay, and the status line says in
///     Arabic that the search did not finish.
///   - a count is always stated, and "nothing found" is said plainly, in one sentence.
/// </summary>
public partial class SearchResultsView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly PagingState<SearchHit> _rows = new();
    private readonly List<KindChoice> _kinds = new();

    private CancellationTokenSource? _cts;
    private int _runId;
    private bool _incomplete;
    private bool _busy;
    private bool _ready;
    private ShownSearch? _shown;

    /// <summary>Creates the screen for one search: the words and the kind the shell was given.</summary>
    public SearchResultsView(ScreenContext context, SearchParameter? parameter)
    {
        _context = context;

        InitializeComponent();

        TitleText.Text = Ar.Search.Title;
        QueryLabel.Text = Ar.Search.Field.Label;
        AutomationProperties.SetName(QueryBox, Ar.Search.Field.Label);
        AutomationProperties.SetHelpText(QueryBox, Ar.Search.Field.Hint);
        AutomationProperties.SetName(KindCombo, Ar.Search.Kind.Label);
        AutomationProperties.SetHelpText(KindCombo, Ar.Search.Hint.Kinds);
        AutomationProperties.SetName(ResultsList, Ar.Search.Results.Label);
        AutomationProperties.SetHelpText(ResultsList, Ar.Search.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RunButton.Content = Ar.Search.Action.Run;
        AutomationProperties.SetName(RunButton, Ar.Search.Action.Run);
        CancelButton.Content = Ar.Search.Action.Cancel;
        AutomationProperties.SetName(CancelButton, Ar.Search.Action.Cancel);
        CancelButton.IsEnabled = false;

        MoreButton.Content = Ar.Common.More;
        AutomationProperties.SetName(MoreButton, Ar.Common.More);

        FillKinds();
        SelectKind(parameter?.Kind ?? SearchKind.Repositories);

        if (parameter is not null)
        {
            QueryBox.Text = parameter.TrimmedText;
        }

        _ready = true;

        RunButton.Click += (_, _) => _ = RunSearchAsync(reset: true, CancellationToken.None);
        CancelButton.Click += (_, _) => Cancel();
        MoreButton.Click += (_, _) => _ = RunSearchAsync(reset: false, CancellationToken.None);
        KindCombo.SelectionChanged += OnKindChanged;
        ResultsList.SelectionChanged += OnSelectionChanged;
        ResultsList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.SearchResults;

    /// <inheritdoc />
    public string AccessibleName => Ar.Search.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.Enter)] = Ar.Search.Hint.Open,
        [new KeyGesture(Key.Escape)] = Ar.Search.Action.Cancel,
        [new KeyGesture(Key.D1, ModifierKeys.Control)] = Ar.Search.Kind.Repositories,
        [new KeyGesture(Key.D2, ModifierKeys.Control)] = Ar.Search.Kind.Issues,
        [new KeyGesture(Key.D3, ModifierKeys.Control)] = Ar.Search.Kind.PullRequests,
        [new KeyGesture(Key.D4, ModifierKeys.Control)] = Ar.Search.Kind.Code,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowSignedOut();
            return Task.CompletedTask;
        }

        if (QueryBox.Text.Trim().Length == 0)
        {
            ShowStatus(Ar.Search.Status.EmptyQuery);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.EmptyQuery, AnnouncementPriority.Polite));
            QueryBox.Focus();
            return Task.CompletedTask;
        }

        return RunSearchAsync(reset: true, ct);
    }

    /// <summary>
    /// The kind this screen is set to, for the shell: Enter in the top bar's field searches with the
    /// kind the reader can see here rather than with one remembered somewhere else.
    /// </summary>
    public SearchKind Kind => SelectedKind;

    /// <summary>
    /// Runs the search that is in the field again, for the shell: pressing Enter on the same words a
    /// second time is a new request, not a reused screen.
    /// </summary>
    public Task RunAgainAsync() => RunSearchAsync(reset: true, CancellationToken.None);

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("search:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(SearchText.FocusId(_rows.Items[index]), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            ResultsList.SelectedIndex = index;
            ResultsList.ScrollIntoView(ResultsList.Items[index]);
            ResultsList.UpdateLayout();

            if (ResultsList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return ResultsList.Focus();
        }

        return false;
    }

    private void FillKinds()
    {
        foreach (var kind in new[] { SearchKind.Repositories, SearchKind.Issues, SearchKind.PullRequests, SearchKind.Code })
        {
            var choice = new KindChoice(kind, SearchText.KindName(kind));
            _kinds.Add(choice);
            KindCombo.Items.Add(choice);
        }
    }

    private void SelectKind(SearchKind kind)
    {
        for (var index = 0; index < _kinds.Count; index++)
        {
            if (_kinds[index].Kind == kind)
            {
                KindCombo.SelectedIndex = index;
                return;
            }
        }

        KindCombo.SelectedIndex = 0;
    }

    private SearchKind SelectedKind =>
        KindCombo.SelectedItem is KindChoice choice ? choice.Kind : SearchKind.Repositories;

    private async Task RunSearchAsync(bool reset, CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowSignedOut();
            return;
        }

        var text = QueryBox.Text.Trim();

        if (text.Length == 0)
        {
            ShowStatus(Ar.Search.Status.EmptyQuery);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.EmptyQuery, AnnouncementPriority.Polite));
            QueryBox.Focus();
            return;
        }

        var kind = SelectedKind;

        // Loading another page of the same search is only possible while GitHub has one to give, and
        // only for the search the rows on screen came from: a page of the old words appended under new
        // ones would put two searches in one list.
        if (!reset && !_rows.HasMore)
        {
            return;
        }

        if (!reset && (_shown is null || !_shown.Matches(text, kind)))
        {
            ShowStatus(Ar.Search.Status.QueryChanged);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.QueryChanged, AnnouncementPriority.Polite));
            return;
        }

        var request = reset
            ? PagedRequest.First
            : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

        // A second run stops the first one instead of racing it: the older answer is dropped by the
        // run id, so a slow reply cannot replace the rows a newer search has already put on screen.
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _cts.Token;
        var runId = ++_runId;

        SetBusy(true);
        ShowStatus(reset ? Ar.Search.Status.Loading : Ar.Common.LoadingMore);

        try
        {
            var page = await _context.Runner
                .RunAsync(
                    SearchOperations.Run,
                    token2 => _context.Search.SearchAsync(new SearchQuery(text, kind, request), token2),
                    token)
                .ConfigureAwait(true);

            if (runId != _runId)
            {
                return;
            }

            // The rows are replaced only now, once an answer exists. Nothing before the answer touches
            // them, which is what keeps the previous results on screen when a search fails.
            if (reset)
            {
                _rows.Reset();
                ResultsList.Items.Clear();
                _incomplete = false;
            }

            var added = _rows.Append(page.Results);
            _incomplete |= page.Incomplete;

            if (reset)
            {
                _shown = new ShownSearch(text, kind);
            }

            AppendRows(page.Items);
            ReportPage(reset, added);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.Canceled)
        {
            ReportStopped(runId);
        }
        catch (OperationCanceledException)
        {
            ReportStopped(runId);
        }
        catch (GitHubException failure)
        {
            if (runId != _runId)
            {
                return;
            }

            var message = _rows.IsEmpty ? Ar.Search.Status.FailedEmpty : Ar.Search.Status.Failed;
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            if (runId == _runId)
            {
                SetBusy(false);
            }
        }
    }

    private void ReportStopped(int runId)
    {
        if (runId != _runId)
        {
            return;
        }

        var message = _rows.IsEmpty ? Ar.Search.Status.CancelledEmpty : Ar.Search.Status.Cancelled;
        ShowStatus(message);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Polite));
    }

    private void ReportPage(bool reset, int added)
    {
        if (!reset && added == 0)
        {
            ShowStatus(SearchText.CountLine(_rows.TotalCount, _rows.Items.Count));
            return;
        }

        if (_rows.TotalCount == 0)
        {
            ShowStatus(SearchText.NoneLine);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Announce.None, AnnouncementPriority.Polite));
            return;
        }

        var lines = new List<string> { SearchText.CountLine(_rows.TotalCount, _rows.Items.Count) };

        if (_incomplete)
        {
            lines.Add(SearchText.IncompleteLine);
        }

        ShowStatus(string.Join(Environment.NewLine, lines));

        var announcement = reset
            ? Strings.Format(Ar.Search.Announce.Found, NumberText.Format(_rows.TotalCount))
            : Strings.Format(Ar.A11y.Announce.LoadedMore, NumberText.Format(added));

        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(announcement, AnnouncementPriority.Polite));
    }

    private void AppendRows(IReadOnlyList<SearchHit> hits)
    {
        foreach (var hit in hits)
        {
            ResultsList.Items.Add(new SearchRow(hit));
        }
    }

    private void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _context.IsDemoSession)
        {
            return;
        }

        // Changing the kind is a decision, not a request: the user runs the search when the words and
        // the kind are both right.
        ShowStatus(Ar.Search.Status.KindChanged);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.KindChanged, AnnouncementPriority.Polite));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsList.SelectedItem is not SearchRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(SearchText.FocusId(row.Hit));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ResultsList.SelectedItem is not SearchRow row)
        {
            return;
        }

        e.Handled = true;
        Open(row.Hit);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
            return;
        }

        if ((modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            var kind = e.Key switch
            {
                Key.D1 or Key.NumPad1 => SearchKind.Repositories,
                Key.D2 or Key.NumPad2 => SearchKind.Issues,
                Key.D3 or Key.NumPad3 => SearchKind.PullRequests,
                Key.D4 or Key.NumPad4 => SearchKind.Code,
                _ => (SearchKind?)null,
            };

            if (kind is { } chosen)
            {
                e.Handled = true;
                SelectKind(chosen);
                return;
            }
        }

        if (e.Key == Key.Enter && QueryBox.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            _ = RunSearchAsync(reset: true, CancellationToken.None);
        }
    }

    private void Cancel()
    {
        if (!_busy || _cts is null)
        {
            ShowStatus(Ar.Search.Status.NothingToCancel);
            return;
        }

        _cts.Cancel();
    }

    private void Open(SearchHit hit)
    {
        if (hit.Kind is SearchKind.Issues or SearchKind.PullRequests)
        {
            if (!hit.HasRepository || hit.Number is not > 0)
            {
                ShowNoRepository();
                return;
            }

            var title = hit.Kind == SearchKind.PullRequests ? Ar.Nav.PullRequests : Ar.Issue.View.Title;
            var entry = new NavigationEntry(
                ScreenIds.IssueDetail,
                ShellRegionId.Detail,
                title,
                new IssueDetailParameter(hit.Owner, hit.Name, hit.Number!.Value));

            _ = _context.Navigate(entry);
            return;
        }

        if (hit.Kind == SearchKind.Code)
        {
            if (!hit.HasRepository || string.IsNullOrEmpty(hit.Path))
            {
                ShowNoRepository();
                return;
            }

            // A code result is found at the default branch, which is the only branch GitHub indexes for
            // code search. A reply that did not name it opens the repository's tree instead, and says so.
            if (string.IsNullOrEmpty(hit.DefaultBranch))
            {
                ShowStatus(Ar.Search.Status.NoBranch);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.NoBranch, AnnouncementPriority.Polite));

                _ = _context.Navigate(new NavigationEntry(
                    ScreenIds.CodeTree,
                    ShellRegionId.List,
                    Ar.Nav.Code,
                    CodePathParameter.Root(hit.Owner, hit.Name)));

                return;
            }

            _ = _context.Navigate(new NavigationEntry(
                ScreenIds.CodeFile,
                ShellRegionId.Detail,
                Ar.Code.File.Title,
                new CodeFileParameter(hit.Owner, hit.Name, hit.Path!, hit.DefaultBranch!)));

            return;
        }

        if (!hit.HasRepository)
        {
            ShowNoRepository();
            return;
        }

        // A repository opens where a repository row opens in the repository list: its issues.
        _ = _context.Navigate(new NavigationEntry(
            ScreenIds.IssuesList,
            ShellRegionId.List,
            Ar.Issue.List.Title,
            new IssueListParameter(hit.Owner, hit.Name)));
    }

    private void ShowNoRepository()
    {
        ShowStatus(Ar.Search.Status.NoRepositoryToOpen);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.NoRepositoryToOpen, AnnouncementPriority.Polite));
    }

    /// <summary>
    /// The demo session has no GitHub account, so the screen says so in Arabic and asks for nothing:
    /// a request there could only fail, and a dialog over the shell is not a demo of the search.
    /// </summary>
    private void ShowSignedOut()
    {
        _rows.Reset();
        ResultsList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        QueryBox.IsEnabled = false;
        KindCombo.IsEnabled = false;
        RunButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        ShowStatus(Ar.Search.Status.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Search.Status.SignedOut, AnnouncementPriority.Polite));
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        RunButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
        MoreButton.IsEnabled = !busy;
        MoreButton.Visibility = !busy && _rows.HasMore ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private sealed record KindChoice(SearchKind Kind, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class SearchRow
    {
        public SearchRow(SearchHit hit) => Hit = hit;

        public SearchHit Hit { get; }

        public override string ToString() => SearchText.DescribeHit(Hit);
    }
}
