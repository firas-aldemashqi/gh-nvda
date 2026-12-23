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
using GhNvda.Services.Paging;
using GhNvda.Services.Projects;

namespace GhNvda.App.Screens.Projects;

/// <summary>
/// One project: what it is, the fields its board defines, and its items with the field values the project
/// sets on each.
///
/// Two reads, not one: the project itself, then a page of its items. They are separate because the items are
/// paged and the project is not, and because a project whose items fail to load still has a title, a state
/// and a description worth showing. The status line says which of the two failed.
/// </summary>
public partial class ProjectDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly ProjectDetailParameter _project;
    private readonly PagingState<ProjectItem> _rows = new();

    /// <summary>Creates the screen for one project.</summary>
    public ProjectDetailView(ScreenContext context, ProjectDetailParameter project)
    {
        _context = context;
        _project = project;

        InitializeComponent();

        HeadingText.Text = project.Title;
        ItemsHeading.Text = Ar.Project.View.Items.Title;
        AutomationProperties.SetName(MetadataPane, Ar.Project.View.Title);
        AutomationProperties.SetName(ItemList, Ar.Project.View.Items.Title);
        AutomationProperties.SetName(ItemDetailPane, Ar.Project.View.Items.Title);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Project.View.Items.More;
        AutomationProperties.SetName(MoreButton, Ar.Project.View.Items.More);

        HintText.Text = Ar.Project.View.Items.ReadOnly;

        RefreshButton.Click += (_, _) => _ = LoadAsync(CancellationToken.None);
        MoreButton.Click += (_, _) => _ = LoadItemsAsync(reset: false, CancellationToken.None);
        ItemList.SelectionChanged += OnItemSelected;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ProjectDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Project.View.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
    };

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return;
        }

        await LoadProjectAsync(ct).ConfigureAwait(true);
        await LoadItemsAsync(reset: true, ct).ConfigureAwait(true);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        switch (elementId)
        {
            case "meta":
                return MetadataPane.Focus();

            case "items":
                return ItemList.Focus();
        }

        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("projectItem:", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(elementId["projectItem:".Length..], out var index))
        {
            return false;
        }

        if (index < 0 || index >= _rows.Items.Count)
        {
            return false;
        }

        ItemList.SelectedIndex = index;
        ItemList.ScrollIntoView(ItemList.Items[index]);
        ItemList.UpdateLayout();

        if (ItemList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
        {
            return item.Focus();
        }

        return ItemList.Focus();
    }

    private async Task LoadProjectAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Project.View.Loading);
        MetadataPane.SetReadableText(Ar.Project.View.Loading);

        try
        {
            var detail = await _context.Runner
                .RunAsync(
                    ProjectOperations.Detail,
                    token => _context.Projects.GetProjectAsync(_project.ProjectId, token),
                    ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowNotFound();
                return;
            }

            HeadingText.Text = Bidi.Isolate("#" + NumberText.Format(detail.Number)) + " " + Bidi.Isolate(detail.Title);
            MetadataPane.SetReadableText(string.Join(Environment.NewLine, ProjectText.MetadataLines(detail)));

            var sentence = Strings.Format(Ar.Project.View.Loaded, Bidi.Isolate(detail.Title));
            ShowStatus(sentence);
            Announce(sentence);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            Announce(Ar.Error.NotImplemented.Body);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnounceAssertive(message);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private async Task LoadItemsAsync(bool reset, CancellationToken ct)
    {
        if (_rows.IsLoading)
        {
            return;
        }

        if (reset)
        {
            _rows.Reset();
            ItemList.Items.Clear();
            ItemDetailPane.SetReadableText(string.Empty);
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
                    ProjectOperations.Detail,
                    token => _context.Projects.GetItemsAsync(_project.ProjectId, page, token),
                    ct)
                .ConfigureAwait(true);

            var added = _rows.Append(result);

            foreach (var item in result.Items)
            {
                ItemList.Items.Add(new ItemRow(item));
            }

            if (reset)
            {
                ReportFirstPage();
            }
            else if (added > 0)
            {
                ShowStatus(Strings.Format(Ar.Project.View.Items.LoadedMore, added));
                Announce(Strings.Format(Ar.A11y.Announce.LoadedMore, added));
            }
        }
        catch (GitHubException failure)
        {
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
            var empty = Ar.Empty.ProjectItems.Title + Environment.NewLine + Ar.Empty.ProjectItems.Body;
            ShowStatus(empty);
            Announce(Ar.Empty.ProjectItems.Title);
            return;
        }

        // The project line already said what loaded; this line says what the items are.
        ShowStatus(Strings.Format(Ar.Project.View.Items.Loaded, _rows.Items.Count));
        Announce(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count));
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Project.View.Error.NotFound);
        ShowStatus(Ar.Project.View.Error.NotFound);
        ItemList.Items.Clear();
        ItemDetailPane.SetReadableText(string.Empty);
        AnnounceAssertive(Ar.Project.View.Error.NotFound);
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.Project.View.Demo);
        ShowStatus(Ar.Project.View.Demo);
        HintText.Text = Ar.Project.View.Demo;
        Announce(Ar.Project.View.Demo);
    }

    private void OnItemSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ItemList.SelectedItem is not ItemRow row)
        {
            ItemDetailPane.SetReadableText(string.Empty);
            return;
        }

        ItemDetailPane.SetReadableText(row.Detail);
        _context.RecordFocus(ProjectText.ItemFocusId(ItemList.SelectedIndex));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadAsync(CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>
    /// One item row. Its title line is what it is and its own title, its metadata line is the state and the
    /// field values the project sets on it, and the pane under the list shows the same facts one per line.
    /// </summary>
    private sealed class ItemRow
    {
        public ItemRow(ProjectItem item)
        {
            Item = item;

            Title = ProjectText.ItemTitle(item);
            Metadata = ProjectText.ItemMetadata(item);
            Badges = Array.Empty<string>();
            Spoken = ProjectText.DescribeItem(item);

            var lines = new List<string> { Title };

            foreach (var field in item.Fields)
            {
                lines.Add(Strings.Format(Ar.Common.Label.Line, field.Name, field.Value));
            }

            if (item.IsArchived)
            {
                lines.Add(Ar.Project.Item.Archived);
            }

            Detail = string.Join(Environment.NewLine, lines);
        }

        public ProjectItem Item { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public string Detail { get; }
    }
}
