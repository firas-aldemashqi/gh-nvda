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
using GhNvda.Services.PullRequests;

namespace GhNvda.App.Screens.PullRequests;

/// <summary>
/// The pull requests of one repository, one page at a time. A row carries the number, the title, the
/// author, the review decision and the time of the last update, which is what the list is for; Enter
/// opens the pull request with its conversation, commits, files, review and merge.
/// </summary>
public partial class PullRequestListView : UserControl, IScreen, IFocusTarget
{
    private readonly PullRequestListParameter? _parameter;
    private readonly PagingState<PullRequestSummary> _rows = new();

    /// <summary>Creates the screen for one repository, or for none when the parameter is null.</summary>
    public PullRequestListView(ScreenContext context, PullRequestListParameter? parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        TitleText.Text = Ar.Pr.List.Title;
        AutomationProperties.SetName(PullRequestList, Ar.Pr.List.Title);
        AutomationProperties.SetHelpText(PullRequestList, Ar.Pr.List.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        MoreButton.Content = Ar.Pr.List.More;
        AutomationProperties.SetName(MoreButton, Ar.Pr.List.More);

        NewButton.Content = Ar.Pr.Compose.New;
        AutomationProperties.SetName(NewButton, Ar.Pr.Compose.New);
        AutomationProperties.SetHelpText(NewButton, Ar.Pr.Compose.Hint.Form);

        RepositoryLineText.Text = parameter is null
            ? string.Empty
            : PullRequestText.RepositoryLine(parameter.FullName);

        RefreshButton.Click += (_, _) => _ = LoadPageAsync(reset: true, CancellationToken.None);
        NewButton.Click += (_, _) => OpenCompose();
        MoreButton.Click += (_, _) => _ = LoadPageAsync(reset: false, CancellationToken.None);
        PullRequestList.SelectionChanged += OnSelectionChanged;
        PullRequestList.KeyDown += OnListKeyDown;
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.PullRequestsList;

    /// <inheritdoc />
    public string AccessibleName => Ar.Pr.List.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Pr.List.Hint.Open,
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
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("pr:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(PullRequestText.FocusId(_rows.Items[index].Number), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            PullRequestList.SelectedIndex = index;
            PullRequestList.ScrollIntoView(PullRequestList.Items[index]);
            PullRequestList.UpdateLayout();

            return PullRequestList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : PullRequestList.Focus();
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
            PullRequestList.Items.Clear();
            ShowStatus(Ar.Pr.List.Loading);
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
                    PullRequestOperations.List,
                    token => Context.PullRequests.GetPullRequestsAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        new PullRequestQuery(PullRequestStateFilter.Open, request),
                        token),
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
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ClearWhenReset(reset);
            ShowStatus(Ar.Pr.List.Error.NotFound);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.List.Error.NotFound, AnnouncementPriority.Assertive));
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

    private void AppendRows(IReadOnlyList<PullRequestSummary> pullRequests)
    {
        foreach (var pullRequest in pullRequests)
        {
            PullRequestList.Items.Add(new PullRequestRow(pullRequest));
        }
    }

    private void ReportFirstPage()
    {
        if (_rows.Items.Count == 0)
        {
            ShowStatus(Ar.Pr.List.Empty.Title + Environment.NewLine + Ar.Pr.List.Empty.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.List.Empty.Title, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(Strings.Format(Ar.Pr.List.Loaded, NumberText.Format(_rows.Items.Count)));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, NumberText.Format(_rows.Items.Count)), AnnouncementPriority.Polite));
    }

    private void ReportMore(int added)
    {
        if (added == 0)
        {
            ShowStatus(Strings.Format(Ar.Pr.List.Loaded, NumberText.Format(_rows.Items.Count)));
            return;
        }

        ShowStatus(Strings.Format(Ar.Pr.List.LoadedMore, NumberText.Format(added)));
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
        PullRequestList.Items.Clear();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PullRequestList.SelectedItem is not PullRequestRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        Context.RecordFocus(PullRequestText.FocusId(row.PullRequest.Number));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || PullRequestList.SelectedItem is not PullRequestRow row || _parameter is null)
        {
            return;
        }

        e.Handled = true;

        var parameter = new PullRequestDetailParameter(_parameter.Owner, _parameter.Name, row.PullRequest.Number);
        var entry = new NavigationEntry(
            ScreenIds.PullRequestDetail,
            ShellRegionId.Detail,
            Ar.Pr.Detail.Title,
            parameter,
            PullRequestText.FocusId(row.PullRequest.Number));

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

    /// <summary>
    /// Opens the new-pull-request form for this repository. It is the one action on this screen that
    /// leaves the screen, and it writes nothing by itself: the form asks before anything is opened.
    /// </summary>
    private void OpenCompose()
    {
        if (_parameter is null)
        {
            ShowStatus(Ar.Pr.List.NoRepository);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.List.NoRepository, AnnouncementPriority.Polite));
            return;
        }

        _ = Context.Navigate(new NavigationEntry(
            ScreenIds.PullRequestCompose,
            ShellRegionId.Detail,
            Ar.Pr.Compose.Title,
            new PullRequestComposeParameter(_parameter.Owner, _parameter.Name)));
    }

    private void ShowWithoutRepository()
    {
        RefreshButton.IsEnabled = false;
        NewButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Pr.List.NoRepository);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.List.NoRepository, AnnouncementPriority.Polite));
    }

    private void ShowDemoState()
    {
        _rows.Reset();
        PullRequestList.Items.Clear();
        NewButton.IsEnabled = false;
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class PullRequestRow
    {
        public PullRequestRow(PullRequestSummary pullRequest) => PullRequest = pullRequest;

        public PullRequestSummary PullRequest { get; }

        public override string ToString() => PullRequestText.DescribeRow(PullRequest);
    }
}
