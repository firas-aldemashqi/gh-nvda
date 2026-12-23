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
using GhNvda.Services.Code;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// The commits of one branch, or the history of one file, newest first, from the same endpoint: the
/// commits list takes a path and answers with the commits that touched it.
///
/// Two things a reader depends on here:
///   a row names the commit by its short hash, its author, its time and its first line, so the list is
///   readable by ear without opening anything;
///   another page is only offered while a full page came back, because this endpoint reports no total and
///   a total invented here would be a number the reader could not check.
/// </summary>
public partial class CommitListView : UserControl, IScreen, IFocusTarget
{
    private readonly CommitListParameter _parameter;
    private readonly PagingState<CommitSummary> _rows = new();

    private CancellationTokenSource? _cts;
    private int _runId;
    private bool _busy;

    /// <summary>Creates the list for one branch, or for one file's history.</summary>
    public CommitListView(ScreenContext context, CommitListParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        var title = parameter.IsHistory ? Ar.Code.History.Title : Ar.Code.Commits.Title;

        TitleText.Text = title;
        AutomationProperties.SetName(CommitList, title);
        AutomationProperties.SetHelpText(CommitList, Ar.Code.Commits.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        RepositoryLineText.Text = CodeText.RepositoryLine(parameter.FullName);
        ScopeLineText.Text = parameter.IsHistory
            ? CodeText.HistoryLine(parameter.Path!)
            : Strings.Format(Ar.Code.File.Branch, Bidi.Isolate(parameter.Branch));

        MoreButton.Content = Ar.Common.More;
        AutomationProperties.SetName(MoreButton, Ar.Common.More);

        MoreButton.Click += (_, _) => _ = LoadAsync(reset: false, CancellationToken.None);
        CommitList.SelectionChanged += OnSelectionChanged;
        CommitList.KeyDown += OnListKeyDown;
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.CodeCommits;

    /// <inheritdoc />
    public string AccessibleName => _parameter.IsHistory ? Ar.Code.History.Title : Ar.Code.Commits.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Code.Commits.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadAsync(reset: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("commit:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < _rows.Items.Count; index++)
        {
            if (!string.Equals(CodeText.CommitRowFocusId(_rows.Items[index].Sha), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            CommitList.SelectedIndex = index;
            CommitList.ScrollIntoView(CommitList.Items[index]);
            CommitList.UpdateLayout();

            return CommitList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : CommitList.Focus();
        }

        return false;
    }

    private async Task LoadAsync(bool reset, CancellationToken ct)
    {
        if (_busy)
        {
            return;
        }

        if (!reset && !_rows.HasMore)
        {
            return;
        }

        var request = reset
            ? PagedRequest.First
            : new PagedRequest(PagedRequest.First.PageSize, _rows.NextCursor);

        _cts?.Dispose();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _cts.Token;
        var runId = ++_runId;

        SetBusy(true);
        ShowStatus(reset ? Ar.Code.Commits.Loading : Ar.Common.LoadingMore);

        try
        {
            var page = await Context.Runner
                .RunAsync(
                    CodeOperations.Commits,
                    token2 => Context.Code.GetCommitsAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Branch,
                        _parameter.Path,
                        request,
                        token2),
                    token)
                .ConfigureAwait(true);

            if (runId != _runId)
            {
                return;
            }

            if (reset)
            {
                _rows.Reset();
                CommitList.Items.Clear();
            }

            var added = _rows.Append(page);

            foreach (var commit in page.Items)
            {
                CommitList.Items.Add(new CommitRow(commit));
            }

            ReportPage(reset, added);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.Canceled)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowStatus(Ar.Code.Commits.Error.NotFound);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Commits.Error.NotFound, AnnouncementPriority.Assertive));
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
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

    private void ReportPage(bool reset, int added)
    {
        if (reset && _rows.TotalCount == 0)
        {
            ShowStatus(_parameter.IsHistory
                ? Ar.Code.History.Empty.Title + Environment.NewLine + Ar.Code.History.Empty.Body
                : Ar.Code.Commits.Empty.Title + Environment.NewLine + Ar.Code.Commits.Empty.Body);

            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(
                    _parameter.IsHistory ? Ar.Code.History.Empty.Title : Ar.Code.Commits.Empty.Title,
                    AnnouncementPriority.Polite));

            return;
        }

        var loaded = Strings.Format(Ar.Code.Commits.Loaded, NumberText.Format(_rows.Items.Count));
        ShowStatus(loaded);

        var announcement = reset
            ? loaded
            : Strings.Format(Ar.A11y.Announce.LoadedMore, NumberText.Format(added));

        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(announcement, AnnouncementPriority.Polite));

        if (reset && CommitList.Items.Count > 0)
        {
            CommitList.SelectedIndex = 0;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CommitList.SelectedItem is not CommitRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        Context.RecordFocus(CodeText.CommitRowFocusId(row.Commit.Sha));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || CommitList.SelectedItem is not CommitRow row)
        {
            return;
        }

        e.Handled = true;

        var parameter = new CommitParameter(_parameter.Owner, _parameter.Name, row.Commit.Sha);
        var entry = new NavigationEntry(ScreenIds.Commit, ShellRegionId.Detail, Ar.Code.Commit.Title, parameter);
        _ = Context.Navigate(entry);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadAsync(reset: true, CancellationToken.None);
        }
    }

    private void ShowDemoState()
    {
        MoreButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        MoreButton.IsEnabled = !busy;
        MoreButton.Visibility = !busy && _rows.HasMore ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One commit row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class CommitRow
    {
        public CommitRow(CommitSummary commit) => Commit = commit;

        public CommitSummary Commit { get; }

        public override string ToString() => CodeText.DescribeCommit(Commit);
    }
}
