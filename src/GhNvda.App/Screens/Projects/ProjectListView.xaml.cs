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
/// The projects linked to one repository: the list, paging, and Enter to open one.
///
/// The section says which projects it shows, because GitHub has projects that belong to a person or an
/// organisation and are not linked to any repository; this list is the repository's own Projects tab, which
/// is the set a reader inside a repository expects. The screen states that in its hint rather than leaving
/// a short list looking like a failed load.
/// </summary>
public partial class ProjectListView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly ProjectListParameter? _repository;
    private readonly PagingState<ProjectSummary> _rows = new();

    /// <summary>Creates the screen for one repository, or for no repository when the parameter is null.</summary>
    public ProjectListView(ScreenContext context, ProjectListParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Project.List.Title;
        AutomationProperties.SetName(ProjectList, Ar.Project.List.Title);
        AutomationProperties.SetHelpText(ProjectList, Ar.Project.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Project.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Project.List.More);

        HintText.Text = Ar.Project.List.Scope;

        RepositoryLineText.Text = repository is null ? string.Empty : ProjectText.RepositoryLine(repository.FullName);

        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        ProjectList.SelectionChanged += OnSelectionChanged;
        ProjectList.KeyDown += OnListKeyDown;
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ProjectsList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Project.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Project.List.Hint.Open,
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
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("project:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(ProjectText.FocusId(_rows.Items[index].Id), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            ProjectList.SelectedIndex = index;
            ProjectList.ScrollIntoView(ProjectList.Items[index]);
            ProjectList.UpdateLayout();

            if (ProjectList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                return item.Focus();
            }

            return ProjectList.Focus();
        }

        return false;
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
            ProjectList.Items.Clear();
            ShowStatus(Ar.Project.List.Loading);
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
                    ProjectOperations.List,
                    token => _context.Projects.GetProjectsAsync(_repository.Owner, _repository.Name, page, token),
                    ct)
                .ConfigureAwait(true);

            var added = _rows.Append(result);

            foreach (var project in result.Items)
            {
                ProjectList.Items.Add(new ProjectRow(project));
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
            var empty = Ar.Empty.Projects.Title + Environment.NewLine + Ar.Empty.Projects.Body;
            ShowStatus(empty);
            Announce(Ar.Empty.Projects.Title);
            return;
        }

        ShowStatus(Strings.Format(Ar.Project.List.Loaded, _rows.Items.Count));
        Announce(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Project.List.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Project.List.LoadedMore, added));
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
        ProjectList.Items.Clear();
    }

    private void ShowWithoutRepository()
    {
        RefreshButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Project.List.NoRepository);
        Announce(Ar.Project.List.NoRepository);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProjectList.SelectedItem is not ProjectRow row)
        {
            return;
        }

        ShowStatus(row.Spoken);
        _context.RecordFocus(ProjectText.FocusId(row.Project.Id));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ProjectList.SelectedItem is not ProjectRow row || _repository is null)
        {
            return;
        }

        e.Handled = true;

        var parameter = new ProjectDetailParameter(_repository.Owner, _repository.Name, row.Project.Id, row.Project.Title);
        var entry = new NavigationEntry(
            ScreenIds.ProjectDetail,
            ShellRegionId.Detail,
            row.Project.Title,
            parameter);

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

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>
    /// One row. The number and the title lead, the state, the item count and the last change are words, and
    /// the row carries one sentence for a reader, which is the same one the status line shows.
    /// </summary>
    private sealed class ProjectRow
    {
        public ProjectRow(ProjectSummary project)
        {
            Project = project;

            Title = Bidi.Isolate("#" + NumberText.Format(project.Number)) + " " + Bidi.Isolate(project.Title);

            Metadata = string.Join(
                " · ",
                Strings.Format(Ar.Project.List.Item.Updated, Bidi.Isolate(DateText.Format(project.UpdatedAt))),
                Strings.Format(Ar.Project.View.Items.Count, NumberText.Format(project.ItemCount)));

            Badges = ProjectText.Badges(project);
            Spoken = ProjectText.DescribeRow(project);
        }

        public ProjectSummary Project { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }
    }
}
