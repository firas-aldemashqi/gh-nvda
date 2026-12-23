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
using GhNvda.Services.Discussions;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Discussions;

/// <summary>
/// The discussions of one repository: the repository's own categories in a filter, an order, paging, and
/// Enter to open one.
///
/// The categories come from GitHub before the first page, because a filter built by the app would offer
/// names the repository does not have. When that read fails the list still opens on every category and says
/// so, instead of showing an empty filter as if the repository had no categories.
/// </summary>
public partial class DiscussionListView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly DiscussionListParameter? _repository;
    private readonly PagingState<DiscussionSummary> _rows = new();
    private bool _ready;
    private bool _categoriesLoaded;
    private bool _fillingCategories;

    /// <summary>Creates the screen for one repository, or for no repository when the parameter is null.</summary>
    public DiscussionListView(ScreenContext context, DiscussionListParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Discussion.List.Title;
        AutomationProperties.SetName(DiscussionList, Ar.Discussion.List.Title);
        AutomationProperties.SetHelpText(DiscussionList, Ar.Discussion.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        AutomationProperties.SetName(CategoryCombo, Ar.Discussion.List.Category.Control);
        AutomationProperties.SetName(SortCombo, Ar.Discussion.List.Sort.Control);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        NewDiscussionButton.Content = Ar.Discussion.List.New;
        AutomationProperties.SetName(NewDiscussionButton, Ar.Discussion.List.New);
        AutomationProperties.SetHelpText(NewDiscussionButton, Ar.Discussion.List.NewHint);

        MoreButton.Content = Ar.Discussion.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Discussion.List.More);

        HintText.Text = Ar.Discussion.List.Hint.Open;

        RepositoryLineText.Text = repository is null ? string.Empty : DiscussionText.RepositoryLine(repository.FullName);

        FillSortChoices();
        CategoryCombo.Items.Add(new CategoryChoice(null, Ar.Discussion.List.Category.All));
        CategoryCombo.SelectedIndex = 0;
        _ready = true;

        CategoryCombo.SelectionChanged += (_, _) => OnQueryChanged();
        SortCombo.SelectionChanged += (_, _) => OnQueryChanged();
        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        NewDiscussionButton.Click += (_, _) => OpenComposer();
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        DiscussionList.SelectionChanged += OnSelectionChanged;
        DiscussionList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.DiscussionsList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Discussion.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.N, ModifierKeys.Control)] = Ar.Discussion.List.New,
        [new KeyGesture(Key.Enter)] = Ar.Discussion.List.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_repository is null)
        {
            ShowWithoutRepository();
            return Task.CompletedTask;
        }

        return LoadFirstPageAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("discussion:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(DiscussionText.FocusId(_rows.Items[index].Number), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            DiscussionList.SelectedIndex = index;
            DiscussionList.ScrollIntoView(DiscussionList.Items[index]);
            DiscussionList.UpdateLayout();

            if (DiscussionList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return DiscussionList.Focus();
        }

        return false;
    }

    private void FillSortChoices()
    {
        SortCombo.Items.Add(new SortChoice(DiscussionSort.RecentlyUpdated, Ar.Discussion.List.Sort.RecentlyUpdated));
        SortCombo.Items.Add(new SortChoice(DiscussionSort.Newest, Ar.Discussion.List.Sort.Newest));
        SortCombo.SelectedIndex = 0;
    }

    /// <summary>
    /// Reads the categories, then the first page. The filter is built from GitHub's answer, and a failure
    /// here is said once and does not stop the list: every discussion still opens under «كل الفئات».
    /// </summary>
    private async Task LoadFirstPageAsync(CancellationToken ct)
    {
        if (_repository is null)
        {
            return;
        }

        if (!_categoriesLoaded)
        {
            await LoadCategoriesAsync(_repository, ct).ConfigureAwait(true);
        }

        await LoadPageAsync(reset: true, ct).ConfigureAwait(true);
    }

    private async Task LoadCategoriesAsync(DiscussionListParameter repository, CancellationToken ct)
    {
        try
        {
            var categories = await _context.Runner
                .RunAsync(
                    DiscussionOperations.List,
                    token => _context.Discussions.GetCategoriesAsync(repository.Owner, repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            var selected = (CategoryCombo.SelectedItem as CategoryChoice)?.Id;

            // Filling the filter must not start a load: the first page is loaded once, after the filter is
            // ready, so an empty list is never requested for a category the reader never chose.
            _fillingCategories = true;

            CategoryCombo.Items.Clear();
            CategoryCombo.Items.Add(new CategoryChoice(null, Ar.Discussion.List.Category.All));

            foreach (var category in categories)
            {
                CategoryCombo.Items.Add(new CategoryChoice(category.Id, category.Name));
            }

            // The filter keeps what the reader had chosen, when that category still exists.
            var restored = 0;

            for (var index = 1; index < CategoryCombo.Items.Count; index++)
            {
                if (selected is { Length: > 0 }
                    && CategoryCombo.Items[index] is CategoryChoice choice
                    && string.Equals(choice.Id, selected, StringComparison.Ordinal))
                {
                    restored = index;
                    break;
                }
            }

            _categoriesLoaded = true;

            CategoryCombo.SelectedIndex = restored;
            _fillingCategories = false;

            if (categories.Count == 0)
            {
                Announce(Ar.Discussion.List.NoCategories);
            }
        }
        catch (GitHubException failure)
        {
            _fillingCategories = false;

            // The list still works over every category; the sentence says the filter is incomplete rather
            // than leaving a single-choice filter that looks like a repository with no categories.
            ShowStatus(Ar.Discussion.List.CategoriesFailed);
            Announce(Ar.Discussion.List.CategoriesFailed);

            if (failure.Error.Kind is not GitHubErrorKind.NotFound)
            {
                ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            }
        }
        catch (OperationCanceledException)
        {
            _fillingCategories = false;
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void OnQueryChanged()
    {
        if (!_ready || _fillingCategories || _repository is null)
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
            DiscussionList.Items.Clear();
            ShowStatus(Ar.Discussion.List.Loading);
        }
        else
        {
            ShowStatus(Ar.Common.LoadingMore);
        }

        _rows.IsLoading = true;
        MoreButton.IsEnabled = false;

        try
        {
            var categoryId = (CategoryCombo.SelectedItem as CategoryChoice)?.Id;
            var sort = (SortCombo.SelectedItem as SortChoice)?.Sort ?? DiscussionSort.RecentlyUpdated;
            var page = reset || _rows.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

            var query = new DiscussionQuery(sort, categoryId, page);

            var result = await _context.Runner
                .RunAsync(
                    DiscussionOperations.List,
                    token => _context.Discussions.GetDiscussionsAsync(_repository.Owner, _repository.Name, query, token),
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

    private void AppendRows(IReadOnlyList<DiscussionSummary> discussions)
    {
        foreach (var discussion in discussions)
        {
            DiscussionList.Items.Add(new DiscussionRow(discussion));
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            var empty = Ar.Empty.Discussions.Title + Environment.NewLine + Ar.Empty.Discussions.Body;
            ShowStatus(empty);
            Announce(Ar.Empty.Discussions.Title);
            return;
        }

        ShowStatus(Strings.Format(Ar.Discussion.List.Loaded, _rows.Items.Count));
        Announce(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Discussion.List.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Discussion.List.LoadedMore, added));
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
        DiscussionList.Items.Clear();
    }

    private void ShowWithoutRepository()
    {
        CategoryCombo.IsEnabled = false;
        SortCombo.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        NewDiscussionButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Discussion.List.NoRepository);
        Announce(Ar.Discussion.List.NoRepository);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DiscussionList.SelectedItem is not DiscussionRow row)
        {
            return;
        }

        ShowStatus(row.Spoken);
        _context.RecordFocus(DiscussionText.FocusId(row.Summary.Number));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DiscussionList.SelectedItem is not DiscussionRow row || _repository is null)
        {
            return;
        }

        e.Handled = true;

        var parameter = new DiscussionDetailParameter(_repository.Owner, _repository.Name, row.Summary.Number);
        var entry = new NavigationEntry(
            ScreenIds.DiscussionDetail,
            ShellRegionId.Detail,
            Ar.Discussion.View.Title,
            parameter);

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
    /// Opens the new-discussion form in the detail region. Opening it is a deliberate step of its own:
    /// nothing is created here, and the list keeps its pages and its selection while the form is open.
    /// </summary>
    private void OpenComposer()
    {
        if (_repository is null)
        {
            return;
        }

        var entry = new NavigationEntry(
            ScreenIds.DiscussionCompose,
            ShellRegionId.Detail,
            Ar.Discussion.Compose.Title,
            new DiscussionComposeParameter(_repository.Owner, _repository.Name));

        _ = _context.Navigate(entry);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>One category choice: GitHub's node id, or null for every category.</summary>
    private sealed record CategoryChoice(string? Id, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>One order choice.</summary>
    private sealed record SortChoice(DiscussionSort Sort, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// One row. The number and the title lead, the category, the state and the comment count are words, and
    /// the row carries one sentence for a reader, which is the same one the status line shows.
    /// </summary>
    private sealed class DiscussionRow
    {
        public DiscussionRow(DiscussionSummary summary)
        {
            Summary = summary;

            Title = Bidi.Isolate("#" + NumberText.Format(summary.Number)) + " " + Bidi.Isolate(summary.Title);

            Metadata = string.Join(
                " · ",
                Strings.Format(Ar.Discussion.List.Item.Updated, Bidi.Isolate(DateText.Format(summary.UpdatedAt))),
                DiscussionText.CommentCount(summary.CommentCount),
                Bidi.Isolate(summary.AuthorLogin));

            Badges = DiscussionText.Badges(summary);
            Spoken = DiscussionText.DescribeRow(summary);
        }

        public DiscussionSummary Summary { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }
    }
}
