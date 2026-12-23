using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.Contracts.Abstractions;
using GhNvda.App.Shell;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Actions;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Actions;

/// <summary>
/// The workflow runs of one repository, newest first, one page at a time. A row carries the workflow,
/// the run number, the state in words, the branch and the time it started, which is everything the list
/// is for; Enter opens the run with its jobs and steps.
/// </summary>
public partial class ActionRunsView : UserControl, IScreen, IFocusTarget
{
    private readonly ActionRunListParameter? _parameter;
    private readonly PagingState<WorkflowRunSummary> _rows = new();

    /// <summary>Creates the screen for one repository, or for none when the parameter is null.</summary>
    public ActionRunsView(ScreenContext context, ActionRunListParameter? parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        TitleText.Text = Ar.Action.List.Title;
        AutomationProperties.SetName(RunList, Ar.Action.List.Title);
        AutomationProperties.SetHelpText(RunList, Ar.Action.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Action.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Action.List.More);

        RepositoryLineText.Text = parameter is null ? string.Empty : Strings.Format(Ar.Action.List.Repository, Bidi.Isolate(parameter.FullName));

        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        RunList.SelectionChanged += OnSelectionChanged;
        RunList.KeyDown += OnListKeyDown;
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ActionRuns;

    /// <inheritdoc />
    public string AccessibleName => Ar.Action.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Action.List.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_parameter is null)
        {
            ShowWithoutRepository();
            return Task.CompletedTask;
        }

        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadPageAsync(reset: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("run:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(ActionText.FocusId(_rows.Items[index].Id), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            RunList.SelectedIndex = index;
            RunList.ScrollIntoView(RunList.Items[index]);
            RunList.UpdateLayout();

            return RunList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : RunList.Focus();
        }

        return false;
    }

    private async Task LoadPageAsync(bool reset, CancellationToken ct)
    {
        if (_parameter is null || _rows.IsLoading)
        {
            return;
        }

        if (reset)
        {
            _rows.Reset();
            RunList.Items.Clear();
            ShowStatus(Ar.Action.List.Loading);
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

            var page = await Context.Runner
                .RunAsync(
                    ActionOperations.List,
                    token => Context.Actions.GetRunsAsync(_parameter.Owner, _parameter.Name, request, token),
                    ct)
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

    private void AppendRows(IReadOnlyList<WorkflowRunSummary> runs)
    {
        foreach (var run in runs)
        {
            RunList.Items.Add(new RunRow(run));
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            ShowStatus(Ar.Empty.Actions.Title + Environment.NewLine + Ar.Empty.Actions.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Empty.Actions.Title, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(Strings.Format(Ar.Action.List.Loaded, _rows.Items.Count));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, _rows.Items.Count), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Action.List.Loaded, _rows.Items.Count));
            return;
        }

        ShowStatus(Strings.Format(Ar.Action.List.LoadedMore, added));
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
        RunList.Items.Clear();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RunList.SelectedItem is not RunRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        Context.RecordFocus(ActionText.FocusId(row.Run.Id));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RunList.SelectedItem is not RunRow row || _parameter is null)
        {
            return;
        }

        e.Handled = true;

        var parameter = new ActionRunParameter(_parameter.Owner, _parameter.Name, row.Run.Id);
        var entry = new NavigationEntry(ScreenIds.ActionRun, ShellRegionId.Detail, Ar.Action.Run.Title, parameter);
        _ = Context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadPageAsync(reset: true, CancellationToken.None);
        }
    }

    private void ShowWithoutRepository()
    {
        RefreshButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Action.List.NoRepository);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Action.List.NoRepository, AnnouncementPriority.Polite));
    }

    private void ShowDemoState()
    {
        _rows.Reset();
        RunList.Items.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class RunRow
    {
        public RunRow(WorkflowRunSummary run) => Run = run;

        public WorkflowRunSummary Run { get; }

        public override string ToString() => ActionText.DescribeRun(Run);
    }
}
