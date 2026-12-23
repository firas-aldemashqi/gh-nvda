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
using GhNvda.Services.Issues;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Issues;

/// <summary>
/// The issues of one repository: filter, order, page, and Enter to open one.
/// It reads through the issue service and shows the four states a reader must be able to tell apart:
/// no repository chosen, no issues at all, no issues under this filter, and a failure.
/// </summary>
public partial class IssueListView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly IssueListParameter? _repository;
    private readonly PagingState<IssueSummary> _rows = new();
    private bool _ready;

    /// <summary>Creates the screen for one repository, or for no repository when the parameter is null.</summary>
    public IssueListView(ScreenContext context, IssueListParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Issue.List.Title;
        AutomationProperties.SetName(IssueList, Ar.Issue.List.Title);
        AutomationProperties.SetHelpText(IssueList, Ar.Issue.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        AutomationProperties.SetName(FilterCombo, Ar.Issue.List.Filter.Control);
        AutomationProperties.SetName(SortCombo, Ar.Issue.List.Sort.Control);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        NewIssueButton.Content = Ar.Issue.List.New;
        AutomationProperties.SetName(NewIssueButton, Ar.Issue.List.New);
        AutomationProperties.SetHelpText(NewIssueButton, Ar.Issue.List.NewHint);

        MoreButton.Content = Ar.Issue.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Issue.List.More);

        RepositoryLineText.Text = repository is null ? string.Empty : IssueText.RepositoryLine(repository.FullName);

        FillChoices();
        _ready = true;

        FilterCombo.SelectionChanged += (_, _) => OnQueryChanged();
        SortCombo.SelectionChanged += (_, _) => OnQueryChanged();
        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        NewIssueButton.Click += (_, _) => OpenComposer();
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        IssueList.SelectionChanged += OnSelectionChanged;
        IssueList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.IssuesList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Issue.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.N, ModifierKeys.Control)] = Ar.Issue.List.New,
        [new KeyGesture(Key.Enter)] = Ar.Issue.List.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_repository is null)
        {
            ShowWithoutRepository();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("issue:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(IssueText.FocusId(_rows.Items[index].Number), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            IssueList.SelectedIndex = index;
            IssueList.ScrollIntoView(IssueList.Items[index]);
            IssueList.UpdateLayout();

            if (IssueList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return IssueList.Focus();
        }

        return false;
    }

    private void FillChoices()
    {
        FilterCombo.Items.Add(new FilterChoice(IssueState.Open, Ar.Issue.List.Filter.Open));
        FilterCombo.Items.Add(new FilterChoice(IssueState.Closed, Ar.Issue.List.Filter.Closed));
        FilterCombo.Items.Add(new FilterChoice(null, Ar.Issue.List.Filter.All));
        FilterCombo.SelectedIndex = 0;

        SortCombo.Items.Add(new SortChoice(IssueSort.RecentlyUpdated, Ar.Issue.List.Sort.RecentlyUpdated));
        SortCombo.Items.Add(new SortChoice(IssueSort.Newest, Ar.Issue.List.Sort.Newest));
        SortCombo.Items.Add(new SortChoice(IssueSort.Oldest, Ar.Issue.List.Sort.Oldest));
        SortCombo.Items.Add(new SortChoice(IssueSort.MostCommented, Ar.Issue.List.Sort.MostCommented));
        SortCombo.SelectedIndex = 0;
    }

    private void OnQueryChanged()
    {
        if (!_ready || _repository is null)
        {
            return;
        }

        _ = LoadPageAsync(reset: true, CancellationToken.None);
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
            IssueList.Items.Clear();
            ShowStatus(Ar.Issue.List.Loading);
        }
        else
        {
            ShowStatus(Ar.Common.LoadingMore);
        }

        _rows.IsLoading = true;
        MoreButton.IsEnabled = false;

        try
        {
            var state = (FilterCombo.SelectedItem as FilterChoice)?.State;
            var sort = (SortCombo.SelectedItem as SortChoice)?.Sort ?? IssueSort.RecentlyUpdated;
            var page = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var query = new IssueQuery(state, sort, page);

            var result = await _context.Runner
                .RunAsync(
                    LogOperations.IssueList,
                    token => _context.Issues.GetIssuesAsync(_repository.Owner, _repository.Name, query, token),
                    ct)
                .ConfigureAwait(true);

            var added = _rows.Append(result);
            AppendRows(result.Items);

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

    private void AppendRows(IReadOnlyList<IssueSummary> issues)
    {
        foreach (var issue in issues)
        {
            IssueList.Items.Add(new IssueRow(issue));
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            ShowStatus(Ar.Empty.Issues.Title + Environment.NewLine + Ar.Empty.Issues.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Empty.Issues.Title, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(Strings.Format(Ar.Issue.List.Loaded, _rows.Items.Count));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Issue.List.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Issue.List.LoadedMore, added));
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
        IssueList.Items.Clear();
    }

    private void ShowWithoutRepository()
    {
        FilterCombo.IsEnabled = false;
        SortCombo.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        NewIssueButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Issue.List.NoRepository);
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.Issue.List.NoRepository, AnnouncementPriority.Polite));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IssueList.SelectedItem is not IssueRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(IssueText.FocusId(row.Summary.Number));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || IssueList.SelectedItem is not IssueRow row || _repository is null)
        {
            return;
        }

        e.Handled = true;

        var parameter = new IssueDetailParameter(_repository.Owner, _repository.Name, row.Summary.Number);
        var entry = new NavigationEntry(ScreenIds.IssueDetail, ShellRegionId.Detail, Ar.Issue.View.Title, parameter);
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
    /// Opens the new-issue form in the detail region. Opening it is a deliberate step of its own: nothing
    /// is created here, and the list keeps its pages and its selection while the form is open.
    /// </summary>
    private void OpenComposer()
    {
        if (_repository is null)
        {
            return;
        }

        var entry = new NavigationEntry(
            ScreenIds.IssueCompose,
            ShellRegionId.Detail,
            Ar.Issue.Compose.Title,
            new IssueComposeParameter(_repository.Owner, _repository.Name));

        _ = _context.Navigate(entry);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private sealed record FilterChoice(IssueState? State, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record SortChoice(IssueSort Sort, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    /// <summary>
    /// One row. The number and the title lead, the state and the labels are words rather than colours, and
    /// the row carries one sentence for a reader, which is the same one the status line shows.
    /// </summary>
    private sealed class IssueRow
    {
        public IssueRow(IssueSummary summary)
        {
            Summary = summary;

            Title = Bidi.Isolate("#" + NumberText.Format(summary.Number)) + " " + Bidi.Isolate(summary.Title);

            Metadata = string.Join(
                " · ",
                Strings.Format(Ar.Issue.List.Item.Updated, Bidi.Isolate(DateText.Format(summary.UpdatedAt))),
                IssueText.CommentCount(summary.CommentCount),
                Bidi.Isolate(summary.AuthorLogin));

            var badges = new List<string>
            {
                summary.State == IssueState.Open ? Ar.Issue.View.State.Open : Ar.Issue.View.State.Closed,
            };

            badges.AddRange(summary.Labels.Where(label => !string.IsNullOrWhiteSpace(label)).Take(3));
            Badges = badges;
            Spoken = IssueText.DescribeRow(summary);
        }

        public IssueSummary Summary { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => Spoken;
    }
}
