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
using GhNvda.Services.Releases;

namespace GhNvda.App.Screens.Releases;

/// <summary>
/// The releases of one repository, and its tags, one list at a time.
///
/// Why one list with a view choice rather than both at once: a release row and a tag row say different
/// things, and mixing them into one list makes a reader hear "release", "tag", "release" with no way to
/// jump to the ones they came for. The choice at the top says which list is on screen, and the screen
/// says it again when the choice changes.
///
/// It shows the states a reader must be able to tell apart: no repository chosen, no releases at all, no
/// tags at all, loading, more loaded, and a failure.
/// </summary>
public partial class ReleaseListView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly ReleaseListParameter? _repository;
    private readonly PagingState<ReleaseRow> _rows = new();
    private bool _ready;
    private bool _tags;

    /// <summary>Creates the screen for one repository, or for no repository when the parameter is null.</summary>
    public ReleaseListView(ScreenContext context, ReleaseListParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Release.List.Title;
        AutomationProperties.SetName(ReleaseList, Ar.Release.List.Title);
        AutomationProperties.SetHelpText(ReleaseList, Ar.Release.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        AutomationProperties.SetName(ViewCombo, Ar.Release.List.View.Control);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Release.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Release.List.More);

        RepositoryLineText.Text = repository is null ? string.Empty : ReleaseText.RepositoryLine(repository.FullName);

        FillChoices();
        _ready = true;

        ViewCombo.SelectionChanged += (_, _) => OnViewChanged();
        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        ReleaseList.SelectionChanged += OnSelectionChanged;
        ReleaseList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ReleasesList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Release.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Release.List.Hint.Open,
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
        if (string.IsNullOrEmpty(elementId))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(_rows.Items[index].FocusId, elementId, StringComparison.Ordinal))
            {
                continue;
            }

            ReleaseList.SelectedIndex = index;
            ReleaseList.ScrollIntoView(ReleaseList.Items[index]);
            ReleaseList.UpdateLayout();

            if (ReleaseList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return ReleaseList.Focus();
        }

        return false;
    }

    private void FillChoices()
    {
        ViewCombo.Items.Add(new ViewChoice(false, Ar.Release.List.View.Releases));
        ViewCombo.Items.Add(new ViewChoice(true, Ar.Release.List.View.Tags));
        ViewCombo.SelectedIndex = 0;
    }

    private void OnViewChanged()
    {
        if (!_ready || _repository is null)
        {
            return;
        }

        var tags = (ViewCombo.SelectedItem as ViewChoice)?.Tags ?? false;

        if (tags == _tags)
        {
            return;
        }

        _tags = tags;
        AutomationProperties.SetName(ReleaseList, _tags ? Ar.Release.List.Tags.Title : Ar.Release.List.Title);
        AutomationProperties.SetHelpText(ReleaseList, Ar.Release.List.Hint.Open);
        MoreButton.Content = _tags ? Ar.Release.List.MoreTags : Ar.Release.List.More;
        AutomationProperties.SetName(MoreButton, _tags ? Ar.Release.List.MoreTags : Ar.Release.List.More);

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
            ReleaseList.Items.Clear();
            ShowStatus(_tags ? Ar.Release.List.LoadingTags : Ar.Release.List.Loading);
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

            if (_tags)
            {
                var tags = await _context.Runner
                    .RunAsync(
                        ReleaseOperations.List,
                        token => _context.Releases.GetTagsAsync(_repository.Owner, _repository.Name, page, token),
                        ct)
                    .ConfigureAwait(true);

                var addedTags = _rows.Append(Map(tags));
                AppendRows(tags.Items);
                Report(reset, addedTags, tags.Items.Count);
            }
            else
            {
                var releases = await _context.Runner
                    .RunAsync(
                        ReleaseOperations.List,
                        token => _context.Releases.GetReleasesAsync(_repository.Owner, _repository.Name, page, token),
                        ct)
                    .ConfigureAwait(true);

                var addedReleases = _rows.Append(Map(releases));
                AppendRows(releases.Items);
                Report(reset, addedReleases, releases.Items.Count);
            }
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

    private static PagedResult<ReleaseRow> Map(PagedResult<ReleaseInfo> page)
    {
        var rows = new List<ReleaseRow>();

        foreach (var release in page.Items)
        {
            rows.Add(ReleaseRow.ForRelease(release));
        }

        return new PagedResult<ReleaseRow>(rows, page.NextCursor, page.TotalCount);
    }

    private static PagedResult<ReleaseRow> Map(PagedResult<TagInfo> page)
    {
        var rows = new List<ReleaseRow>();

        foreach (var tag in page.Items)
        {
            rows.Add(ReleaseRow.ForTag(tag));
        }

        return new PagedResult<ReleaseRow>(rows, page.NextCursor, page.TotalCount);
    }

    private void AppendRows(IReadOnlyList<ReleaseInfo> releases)
    {
        foreach (var release in releases)
        {
            ReleaseList.Items.Add(ReleaseRow.ForRelease(release));
        }
    }

    private void AppendRows(IReadOnlyList<TagInfo> tags)
    {
        foreach (var tag in tags)
        {
            ReleaseList.Items.Add(ReleaseRow.ForTag(tag));
        }
    }

    private void Report(bool reset, int added, int received)
    {
        if (reset && _rows.Items.Count == 0)
        {
            ShowStatus(_tags
                ? Ar.Empty.Tags.Title + Environment.NewLine + Ar.Empty.Tags.Body
                : Ar.Empty.Releases.Title + Environment.NewLine + Ar.Empty.Releases.Body);

            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(
                    _tags ? Ar.Empty.Tags.Title : Ar.Empty.Releases.Title,
                    AnnouncementPriority.Polite));
            return;
        }

        if (reset)
        {
            var loaded = Strings.Format(
                _tags ? Ar.Release.List.LoadedTags : Ar.Release.List.Loaded,
                NumberText.Format(_rows.Items.Count));

            ShowStatus(loaded);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(loaded, AnnouncementPriority.Polite));
            return;
        }

        if (added == 0 || received == 0)
        {
            ShowStatus(Strings.Format(_tags ? Ar.Release.List.LoadedTags : Ar.Release.List.Loaded, NumberText.Format(_rows.Items.Count)));
            return;
        }

        ShowStatus(Strings.Format(_tags ? Ar.Release.List.LoadedMoreTags : Ar.Release.List.LoadedMore, NumberText.Format(added)));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.LoadedMore, NumberText.Format(added)), AnnouncementPriority.Polite));
    }

    private void ClearWhenReset(bool reset)
    {
        if (!reset)
        {
            return;
        }

        _rows.Reset();
        _rows.IsLoading = true;
        ReleaseList.Items.Clear();
    }

    private void ShowWithoutRepository()
    {
        ViewCombo.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Release.List.NoRepository);
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.Release.List.NoRepository, AnnouncementPriority.Polite));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReleaseList.SelectedItem is not ReleaseRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        _context.RecordFocus(row.FocusId);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ReleaseList.SelectedItem is not ReleaseRow row || _repository is null)
        {
            return;
        }

        e.Handled = true;

        // A tag opens the release cut from it. A tag with nothing published lands on a detail screen that
        // says so in one Arabic sentence, instead of a row that does nothing when it is opened.
        var parameter = new ReleaseDetailParameter(_repository.Owner, _repository.Name, row.TagName);
        var title = Strings.Format(Ar.Release.Detail.Title, Bidi.Isolate(parameter.TagName));
        var entry = new NavigationEntry(ScreenIds.ReleaseDetail, ShellRegionId.Detail, title, parameter);
        _ = _context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadPageAsync(reset: true, CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private sealed record ViewChoice(bool Tags, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// One row of either list. Its text is the two lines a reader hears, and its focus id is what a back
    /// step returns to.
    /// </summary>
    private sealed class ReleaseRow
    {
        private readonly string _text;

        private ReleaseRow(string tagName, string focusId, string text)
        {
            TagName = tagName;
            FocusId = focusId;
            _text = text;
        }

        public string TagName { get; }

        public string FocusId { get; }

        public static ReleaseRow ForRelease(ReleaseInfo release) =>
            new(release.TagName, ReleaseText.FocusId(release.TagName), ReleaseText.DescribeRow(release));

        public static ReleaseRow ForTag(TagInfo tag) =>
            new(tag.Name, ReleaseText.TagFocusId(tag.Name), ReleaseText.DescribeTagRow(tag));

        public override string ToString() => _text;
    }
}
