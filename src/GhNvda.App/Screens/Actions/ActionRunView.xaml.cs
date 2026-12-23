using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.Contracts.Abstractions;
using GhNvda.App.Shell;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Actions;
using GhNvda.Services.Paging;

namespace GhNvda.App.Screens.Actions;

/// <summary>
/// One workflow run: the workflow's name, which run of it this is, the state in words, the branch, the
/// event and both times, then every job, the steps of the job the reader is on, the log of that job or of
/// one of its steps, the artifacts the run left behind, and the three actions GitHub allows on a run.
///
/// The state is the reason this screen exists in this shape: GitHub reports a run, a job and a step with
/// a status and a conclusion, and a reader hears «نجحت» or «فشلت» rather than the token GitHub sent.
///
/// Two rules shape the rest. A log is GitHub's own Latin text, so every line of it is isolated before it
/// reaches the pane, and a log longer than the app reads says so instead of stopping without a word. And
/// the three actions are never offered blind: <see cref="RunActionPlanner"/> decides what GitHub would
/// accept, the pane above the buttons says what is offered and why the rest is not, and each of the three
/// asks a question that names the run before anything leaves the machine.
/// </summary>
public partial class ActionRunView : UserControl, IScreen, IFocusTarget
{
    private readonly ActionRunParameter _parameter;
    private readonly PagingState<WorkflowArtifact> _artifacts = new();

    private WorkflowRunDetail? _run;
    private WorkflowJob? _job;
    private WorkflowArtifact? _selectedArtifact;
    private CancellationTokenSource? _downloadCancellation;
    private string? _savedArtifactPath;
    private bool _downloadingArtifact;
    private bool _readingLog;
    private bool _busy;

    /// <summary>Creates the screen for one run.</summary>
    public ActionRunView(ScreenContext context, ActionRunParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        JobsTitleText.Text = Ar.Action.Run.Jobs;
        StepsTitleText.Text = Ar.Action.Run.Steps.Title;
        LogTitleText.Text = Ar.Action.Log.Title;
        LogScopeLabel.Text = Ar.Action.Log.Scope.Label;
        ArtifactsTitleText.Text = Ar.Action.Artifact.Title;
        ActionsTitleText.Text = Ar.Action.Command.Title;

        AutomationProperties.SetName(MetadataPane, Ar.Action.Run.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Action.Run.Hint.Read);
        AutomationProperties.SetName(JobList, Ar.Action.Run.Jobs);
        AutomationProperties.SetName(StepsPane, Ar.Action.Run.Steps.Title);
        AutomationProperties.SetName(LogScopePicker, Ar.Action.Log.Scope.Label);
        AutomationProperties.SetName(LogPane, Ar.Action.Log.Title);
        AutomationProperties.SetName(ArtifactList, Ar.Action.Artifact.Title);
        AutomationProperties.SetHelpText(ArtifactList, Ar.Action.Artifact.Hint.Download);
        AutomationProperties.SetName(ActionStatePane, Ar.Action.Command.Title);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        ReadLogButton.Content = Ar.Action.Log.Read;
        AutomationProperties.SetName(ReadLogButton, Ar.Action.Log.Read);
        AutomationProperties.SetHelpText(ReadLogButton, Ar.Action.Log.Hint);

        DownloadArtifactButton.Content = Ar.Action.Artifact.Download;
        AutomationProperties.SetName(DownloadArtifactButton, Ar.Action.Artifact.Download);
        DownloadArtifactButton.IsEnabled = false;

        MoreArtifactsButton.Content = Ar.Action.Artifact.More;
        AutomationProperties.SetName(MoreArtifactsButton, Ar.Action.Artifact.More);

        CancelArtifactButton.Content = Ar.Progress.Download.Cancel;
        AutomationProperties.SetName(CancelArtifactButton, Ar.Progress.Download.Cancel);

        OpenArtifactFolderButton.Content = Ar.Progress.Download.OpenFolder;
        AutomationProperties.SetName(OpenArtifactFolderButton, Ar.Progress.Download.OpenFolder);

        ReRunButton.Content = Ar.Action.Command.ReRun;
        AutomationProperties.SetName(ReRunButton, Ar.Action.Command.ReRun);

        ReRunFailedButton.Content = Ar.Action.Command.ReRunFailed;
        AutomationProperties.SetName(ReRunFailedButton, Ar.Action.Command.ReRunFailed);

        CancelRunButton.Content = Ar.Action.Command.Cancel;
        AutomationProperties.SetName(CancelRunButton, Ar.Action.Command.Cancel);

        // The bar's own milestones are spoken through the screen, so the shell announces them the same way
        // it announces everything else this screen says.
        Progress.AnnouncementRequested += (_, request) => AnnouncementRequested?.Invoke(this, request);

        JobList.SelectionChanged += OnJobSelected;
        LogScopePicker.SelectionChanged += OnLogScopeChanged;
        ArtifactList.SelectionChanged += OnArtifactSelected;
        ArtifactList.KeyDown += OnArtifactKeyDown;

        ReadLogButton.Click += (_, _) => _ = ReadLogAsync();
        DownloadArtifactButton.Click += (_, _) => _ = DownloadArtifactAsync();
        MoreArtifactsButton.Click += (_, _) => _ = LoadArtifactsAsync(reset: false, announce: false, CancellationToken.None);
        CancelArtifactButton.Click += (_, _) => CancelDownload();
        OpenArtifactFolderButton.Click += (_, _) => OpenArtifactFolder();

        ReRunButton.Click += (_, _) => _ = ReRunAsync();
        ReRunFailedButton.Click += (_, _) => _ = ReRunFailedAsync();
        CancelRunButton.Click += (_, _) => _ = CancelRunAsync();
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ActionRun;

    /// <inheritdoc />
    public string AccessibleName => Ar.Action.Run.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        // No shortcut starts a re-run or a cancel: both change work someone may be waiting for, so both
        // are a button that asks a question and nothing else.
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadRunAsync(announceLoaded: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId))
        {
            return false;
        }

        if (elementId.StartsWith("job:", StringComparison.Ordinal))
        {
            return FocusJob(elementId);
        }

        if (!elementId.StartsWith("artifact:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < ArtifactList.Items.Count; index++)
        {
            if (ArtifactList.Items[index] is not ArtifactRow row
                || !string.Equals(ActionText.ArtifactFocusId(row.Artifact.Id), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            ArtifactList.SelectedIndex = index;
            ArtifactList.ScrollIntoView(ArtifactList.Items[index]);
            ArtifactList.UpdateLayout();

            return ArtifactList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : ArtifactList.Focus();
        }

        return false;
    }

    private bool FocusJob(string elementId)
    {
        for (var index = 0; index < JobList.Items.Count; index++)
        {
            if (JobList.Items[index] is not JobRow row
                || !string.Equals(ActionText.JobFocusId(row.Job.Id), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            JobList.SelectedIndex = index;
            JobList.ScrollIntoView(JobList.Items[index]);
            JobList.UpdateLayout();

            return JobList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : JobList.Focus();
        }

        return false;
    }

    private async Task LoadRunAsync(bool announceLoaded, CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Action.Run.Loading);
        JobList.Items.Clear();
        StepsPane.SetReadableText(Ar.Action.Run.Steps.Empty);
        LogPane.SetReadableText(string.Empty);
        LogScopePicker.Items.Clear();
        _job = null;
        _run = null;
        ShowStatus(Ar.Action.Run.Loading);
        ShowActions(null);

        try
        {
            var run = await Context.Runner
                .RunAsync(
                    ActionOperations.Run,
                    token => Context.Actions.GetRunAsync(_parameter.Owner, _parameter.Name, _parameter.RunId, token),
                    ct)
                .ConfigureAwait(true);

            ShowRun(run, announceLoaded);
            await LoadArtifactsAsync(reset: true, announce: announceLoaded, CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            Announce(Ar.Error.NotImplemented.Body, assertive: false);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            MetadataPane.SetReadableText(Ar.Action.Run.Error.NotFound);
            ShowStatus(Ar.Action.Run.Error.NotFound);
            Announce(Ar.Action.Run.Error.NotFound, assertive: true);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void ShowRun(WorkflowRunDetail run, bool announceLoaded)
    {
        _run = run;

        TitleText.Text = ActionText.RunTitle(run);
        RunNumberText.Text = ActionText.RunNumberLine(run);
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, ActionText.RunMetadataLines(run)));

        foreach (var job in run.Jobs)
        {
            JobList.Items.Add(new JobRow(job));
        }

        if (run.Jobs.Count > 0)
        {
            JobList.SelectedIndex = 0;
        }
        else
        {
            StepsPane.SetReadableText(Ar.Action.Run.Steps.Empty);
            RebuildLogScopes(null);
        }

        ShowActions(RunActionPlanner.Plan(run));

        if (!announceLoaded)
        {
            return;
        }

        var loaded = Strings.Format(Ar.Action.Run.Loaded, Bidi.Isolate(NumberText.Format(run.RunNumber)));
        ShowStatus(loaded);
        Announce(loaded, assertive: false);
    }

    // ------------------------------------------------------------------ the log

    /// <summary>
    /// Fills the log scope picker for one job: the whole job first, then one entry per step, so a reader
    /// can ask for exactly the log of the step that failed instead of hunting through the whole job.
    /// </summary>
    private void RebuildLogScopes(WorkflowJob? job)
    {
        LogScopePicker.Items.Clear();
        LogScopePicker.Items.Add(new LogScope(null, Ar.Action.Log.Scope.WholeJob));

        foreach (var step in job?.Steps ?? Array.Empty<WorkflowStep>())
        {
            LogScopePicker.Items.Add(new LogScope(step.Number, ActionText.LogScopeStep(step)));
        }

        LogScopePicker.SelectedIndex = 0;
        LogPane.SetReadableText(string.Empty);
    }

    private async Task ReadLogAsync()
    {
        if (_readingLog || Context.IsDemoSession)
        {
            return;
        }

        if (_job is not { } job)
        {
            ShowStatus(Ar.Action.Log.NoJob);
            Announce(Ar.Action.Log.NoJob, assertive: true);
            JobList.Focus();
            return;
        }

        var scope = LogScopePicker.SelectedItem as LogScope;
        var request = new ActionLogRequest(_parameter.Owner, _parameter.Name, job.Id, scope?.StepNumber);

        _readingLog = true;
        ReadLogButton.IsEnabled = false;
        LogPane.SetReadableText(Ar.Action.Log.Loading);
        ShowStatus(Ar.Action.Log.Loading);

        try
        {
            var log = await Context.Runner
                .RunAsync(
                    ActionOperations.Log,
                    token => Context.ActionDownloads.ReadLogAsync(request, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var text = ActionText.LogText(log.Text, log.Truncated);

            LogPane.SetReadableText(text.Length == 0 ? ActionText.LogEmpty() : text);
            ShowStatus(Ar.Action.Log.Loaded);
            Announce(Ar.Action.Log.Loaded, assertive: false);
        }
        catch (GitHubException failure)
        {
            // The sentence names the read that failed; the dialog says what GitHub said, and the technical
            // detail stays in the log, where a developer reads it.
            var message = ActionText.LogFailed(ErrorText.Body(failure.Error));

            LogPane.SetReadableText(message);
            ShowStatus(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _readingLog = false;
            ReadLogButton.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------ the artifacts

    private async Task LoadArtifactsAsync(bool reset, bool announce, CancellationToken ct)
    {
        if (_artifacts.IsLoading || Context.IsDemoSession)
        {
            return;
        }

        if (reset)
        {
            _artifacts.Reset();
            ArtifactList.Items.Clear();
            _selectedArtifact = null;
            DownloadArtifactButton.IsEnabled = false;
            ArtifactCountText.Text = string.Empty;
            ShowArtifactStatus(Ar.Action.Artifact.Loading);
        }

        _artifacts.IsLoading = true;
        MoreArtifactsButton.IsEnabled = false;

        try
        {
            var request = reset || _artifacts.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _artifacts.NextCursor);

            var page = await Context.Runner
                .RunAsync(
                    ActionOperations.Artifacts,
                    token => Context.Actions.GetArtifactsAsync(_parameter.Owner, _parameter.Name, _parameter.RunId, request, token),
                    ct)
                .ConfigureAwait(true);

            _artifacts.Append(page);

            foreach (var artifact in page.Items)
            {
                ArtifactList.Items.Add(new ArtifactRow(artifact, ActionText.DescribeArtifact(artifact)));
            }

            ArtifactCountText.Text = ActionText.ArtifactCount(_artifacts.Items.Count);

            if (_artifacts.Items.Count == 0)
            {
                ShowArtifactStatus(Ar.Action.Artifact.Empty);

                if (announce)
                {
                    Announce(Ar.Action.Artifact.Empty, assertive: false);
                }

                return;
            }

            var loaded = Strings.Format(Ar.Action.Artifact.Loaded, NumberText.Format(_artifacts.Items.Count));
            ShowArtifactStatus(loaded);

            if (reset && announce)
            {
                Announce(loaded, assertive: false);
            }
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowArtifactStatus(Ar.Action.Run.Error.NotFound);

            if (announce)
            {
                Announce(Ar.Action.Run.Error.NotFound, assertive: true);
            }
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowArtifactStatus(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowArtifactStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _artifacts.IsLoading = false;
            MoreArtifactsButton.IsEnabled = true;
            MoreArtifactsButton.Visibility = _artifacts.HasMore ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async Task DownloadArtifactAsync()
    {
        if (_downloadingArtifact)
        {
            return;
        }

        if (_selectedArtifact is not { } artifact)
        {
            ShowArtifactStatus(Ar.Action.Artifact.NoSelection);
            Announce(Ar.Action.Artifact.NoSelection, assertive: true);
            ArtifactList.Focus();
            return;
        }

        if (artifact.Expired)
        {
            // An expired artifact is still a row, and GitHub would answer 410 for it: the refusal is said
            // here instead of being discovered from a failed download.
            ShowArtifactStatus(Ar.Action.Artifact.ExpiredRefused);
            Announce(Ar.Action.Artifact.ExpiredRefused, assertive: true);
            return;
        }

        var artifactName = artifact.Name;
        var started = ActionText.ArtifactDownloadStarted(artifactName);
        var total = artifact.SizeInBytes;

        _downloadingArtifact = true;
        _savedArtifactPath = null;
        _downloadCancellation = new CancellationTokenSource();

        DownloadArtifactButton.IsEnabled = false;
        CancelArtifactButton.Visibility = Visibility.Visible;
        CancelArtifactButton.IsEnabled = true;
        OpenArtifactFolderButton.Visibility = Visibility.Collapsed;

        Progress.Begin(started);
        ShowArtifactStatus(started);
        Announce(started, assertive: false);

        // The callback runs on the thread that created it, which is this one, so every write below is a
        // window update on the UI thread. The bar moves once every five per cent; the line under it carries
        // the exact byte count and is not a live region, so it is free to be precise.
        var lastPercent = -1;
        var progress = new Progress<long>(bytes =>
        {
            var percent = total > 0 ? (int)Math.Clamp(bytes * 100 / total, 0, 100) : 0;

            if (percent != lastPercent && (percent % 5 == 0 || percent == 100))
            {
                lastPercent = percent;
                Progress.Report(percent, started);
            }

            ShowArtifactStatus(ActionText.ArtifactDownloadProgress(bytes, total, percent));
        });

        try
        {
            var request = new ActionArtifactRequest(_parameter.Owner, _parameter.Name, artifact);

            var result = await Context.Runner
                .RunAsync(
                    ActionOperations.ArtifactDownload,
                    token => Context.ActionDownloads.DownloadArtifactAsync(request, progress, token),
                    _downloadCancellation.Token)
                .ConfigureAwait(true);

            _savedArtifactPath = result.FilePath;

            Progress.Complete(Strings.Format(
                Ar.A11y.Announce.DownloadSaved,
                Bidi.Isolate(artifactName),
                result.FilePath));

            ShowArtifactStatus(ActionText.ArtifactDownloadFinished(artifactName, result.FilePath));

            OpenArtifactFolderButton.Visibility = Visibility.Visible;
            OpenArtifactFolderButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            var cancelled = ActionText.ArtifactDownloadCancelled();
            Progress.Reset();
            ShowArtifactStatus(cancelled);
            Announce(cancelled, assertive: false);
        }
        catch (GitHubException failure)
        {
            var failed = ActionText.ArtifactDownloadFailed(artifactName);
            var message = ErrorText.Body(failure.Error);

            Progress.Reset();
            ShowArtifactStatus(failed + Environment.NewLine + message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            _downloadingArtifact = false;
            _downloadCancellation?.Dispose();
            _downloadCancellation = null;

            CancelArtifactButton.Visibility = Visibility.Collapsed;
            DownloadArtifactButton.IsEnabled = _selectedArtifact is not null;
        }
    }

    private void CancelDownload()
    {
        if (!_downloadingArtifact || _downloadCancellation is null)
        {
            return;
        }

        CancelArtifactButton.IsEnabled = false;
        _downloadCancellation.Cancel();
    }

    private void OpenArtifactFolder()
    {
        if (_savedArtifactPath is null)
        {
            return;
        }

        try
        {
            // Explorer selects the file, so the reader lands on the thing they just downloaded rather than
            // on a folder they have to search.
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _savedArtifactPath + "\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception exception)
        {
            // Opening a folder can fail on a machine whose shell is restricted. It is recorded, and the
            // reader is told the path is still on the screen above.
            Context.Logger.Error(ActionOperations.ArtifactDownload, exception);
            var message = Ar.Release.Download.OpenFolderFailed;
            ShowArtifactStatus(message);
            Announce(message, assertive: true);
        }
    }

    // --------------------------------------------------------------- the actions

    /// <summary>
    /// Shows what may be done to the run and the buttons that do it, or the reasons nothing may be done.
    /// A null plan is a run that has not been read: the pane says so and no button appears, so nothing can
    /// be sent for a run whose state is unknown.
    /// </summary>
    private void ShowActions(RunActionPlan? plan)
    {
        if (plan is null)
        {
            ActionStatePane.SetReadableText(ActionText.ActionsUnavailable());
            ReRunButton.Visibility = Visibility.Collapsed;
            ReRunFailedButton.Visibility = Visibility.Collapsed;
            CancelRunButton.Visibility = Visibility.Collapsed;
            return;
        }

        ActionStatePane.SetReadableText(string.Join(Environment.NewLine, ActionText.ActionStateLines(plan)));

        ReRunButton.Visibility = plan.CanReRun ? Visibility.Visible : Visibility.Collapsed;
        ReRunFailedButton.Visibility = plan.CanReRunFailed ? Visibility.Visible : Visibility.Collapsed;
        CancelRunButton.Visibility = plan.CanCancel ? Visibility.Visible : Visibility.Collapsed;

        SetBusy(_busy);
    }

    private async Task ReRunAsync()
    {
        if (_busy || _run is not { } run || !RunActionPlanner.Plan(run).CanReRun)
        {
            return;
        }

        if (!ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Action.Confirm.ReRun.Title,
            ActionText.ReRunQuestion(run),
            Ar.Action.Command.ReRun))
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Action.Command.Busy);

        try
        {
            await Context.Runner
                .RunAsync(
                    ActionOperations.ReRun,
                    token => Context.Actions.ReRunAsync(_parameter.Owner, _parameter.Name, run.Id, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var requested = ActionText.ReRunRequested(run.RunNumber);
            Announce(requested, assertive: false);

            // The new attempt is a fact on GitHub, so the screen is read again instead of guessing what the
            // attempt number became. The sentence stays on the status line afterwards, so what the screen
            // says is the request that was sent and not a screen that looks like it is still loading.
            await LoadRunAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
            ShowStatus(requested);
        }
        catch (GitHubException failure)
        {
            ReportActionFailure(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ReRunFailedAsync()
    {
        if (_busy || _run is not { } run || !RunActionPlanner.Plan(run).CanReRunFailed)
        {
            return;
        }

        if (!ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Action.Confirm.ReRunFailed.Title,
            ActionText.ReRunFailedQuestion(run),
            Ar.Action.Command.ReRunFailed))
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Action.Command.Busy);

        try
        {
            await Context.Runner
                .RunAsync(
                    ActionOperations.ReRunFailed,
                    token => Context.Actions.ReRunFailedJobsAsync(_parameter.Owner, _parameter.Name, run.Id, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var requested = ActionText.ReRunFailedRequested(run.RunNumber);
            Announce(requested, assertive: false);

            await LoadRunAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
            ShowStatus(requested);
        }
        catch (GitHubException failure)
        {
            ReportActionFailure(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task CancelRunAsync()
    {
        if (_busy || _run is not { } run || !RunActionPlanner.Plan(run).CanCancel)
        {
            return;
        }

        if (!ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Action.Confirm.Cancel.Title,
            ActionText.CancelQuestion(run),
            Ar.Action.Command.Cancel))
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Action.Command.Busy);

        try
        {
            await Context.Runner
                .RunAsync(
                    ActionOperations.Cancel,
                    token => Context.Actions.CancelRunAsync(_parameter.Owner, _parameter.Name, run.Id, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var requested = ActionText.CancelRequested(run.RunNumber);
            Announce(requested, assertive: false);

            await LoadRunAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
            ShowStatus(requested);
        }
        catch (GitHubException failure) when (failure.Error.StatusCode == 409)
        {
            // 409 Conflict is GitHub saying the run is no longer going: the cancel did not happen, and the
            // screen says exactly that instead of a generic failure.
            var refused = ActionText.CancelRefused();
            Announce(refused, assertive: true);
            await LoadRunAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
            ShowStatus(refused);
        }
        catch (GitHubException failure)
        {
            ReportActionFailure(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ReportActionFailure(GitHubException failure)
    {
        var message = ActionText.ActionFailed(ErrorText.Body(failure.Error));
        ShowStatus(message);
        Announce(message, assertive: true);
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;

        ReRunButton.IsEnabled = !busy;
        ReRunFailedButton.IsEnabled = !busy;
        CancelRunButton.IsEnabled = !busy;
    }

    private void OnJobSelected(object sender, SelectionChangedEventArgs e)
    {
        if (JobList.SelectedItem is not JobRow row)
        {
            return;
        }

        _job = row.Job;
        StepsPane.SetReadableText(ActionText.StepsText(row.Job));
        RebuildLogScopes(row.Job);
        ShowStatus(row.ToString());
        Context.RecordFocus(ActionText.JobFocusId(row.Job.Id));
    }

    private void OnLogScopeChanged(object sender, SelectionChangedEventArgs e)
    {
        // Choosing another scope drops the text of the previous one: a log left on screen under a
        // different scope would be read as if it belonged to the new one.
        LogPane.SetReadableText(string.Empty);
    }

    private void OnArtifactSelected(object sender, SelectionChangedEventArgs e)
    {
        _selectedArtifact = (ArtifactList.SelectedItem as ArtifactRow)?.Artifact;
        DownloadArtifactButton.IsEnabled = _selectedArtifact is not null && !_downloadingArtifact;

        if (ArtifactList.SelectedItem is ArtifactRow row)
        {
            ShowArtifactStatus(row.Text);
            Context.RecordFocus(ActionText.ArtifactFocusId(row.Artifact.Id));
        }
    }

    private void OnArtifactKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ArtifactList.SelectedItem is not ArtifactRow)
        {
            return;
        }

        e.Handled = true;
        _ = DownloadArtifactAsync();
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        StepsPane.SetReadableText(string.Empty);
        LogPane.SetReadableText(string.Empty);
        ArtifactList.Items.Clear();
        ArtifactCountText.Text = string.Empty;
        ShowActions(null);
        ShowStatus(Ar.App.Demo.SignedOut);
        Announce(Ar.App.Demo.SignedOut, assertive: false);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadRunAsync(announceLoaded: true, CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void ShowArtifactStatus(string text) => ArtifactStatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));

    /// <summary>One job. Its text is the sentence a reader hears.</summary>
    private sealed class JobRow
    {
        public JobRow(WorkflowJob job) => Job = job;

        public WorkflowJob Job { get; }

        public override string ToString() => ActionText.DescribeJob(Job);
    }

    /// <summary>One scope the log can be read for: the whole job, or one step of it.</summary>
    private sealed class LogScope
    {
        private readonly string _text;

        public LogScope(int? stepNumber, string text)
        {
            StepNumber = stepNumber;
            _text = text;
        }

        public int? StepNumber { get; }

        public override string ToString() => _text;
    }

    /// <summary>One artifact. Its text is the sentence a reader hears.</summary>
    private sealed class ArtifactRow
    {
        public ArtifactRow(WorkflowArtifact artifact, string text)
        {
            Artifact = artifact;
            Text = text;
        }

        public WorkflowArtifact Artifact { get; }

        public string Text { get; }

        public override string ToString() => Text;
    }
}
