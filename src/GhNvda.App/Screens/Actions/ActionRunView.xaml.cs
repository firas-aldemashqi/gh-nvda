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

namespace GhNvda.App.Screens.Actions;

/// <summary>
/// One workflow run: the workflow's name, which run of it this is, the state in words, the branch, the
/// event and both times, then every job and the steps of the job the reader is on.
///
/// The state is the reason this screen exists in this shape: GitHub reports a run, a job and a step with
/// a status and a conclusion, and a reader hears "نجحت" or "فشلت" rather than the token GitHub sent.
/// </summary>
public partial class ActionRunView : UserControl, IScreen, IFocusTarget
{
    private readonly ActionRunParameter _parameter;

    /// <summary>Creates the screen for one run.</summary>
    public ActionRunView(ScreenContext context, ActionRunParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        JobsTitleText.Text = Ar.Action.Run.Jobs;
        StepsTitleText.Text = Ar.Action.Run.Steps.Title;

        AutomationProperties.SetName(MetadataPane, Ar.Action.Run.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Action.Run.Hint.Read);
        AutomationProperties.SetName(JobList, Ar.Action.Run.Jobs);
        AutomationProperties.SetName(StepsPane, Ar.Action.Run.Steps.Title);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        JobList.SelectionChanged += OnJobSelected;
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

        return LoadRunAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("job:", StringComparison.Ordinal))
        {
            return false;
        }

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

    private async Task LoadRunAsync(CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Action.Run.Loading);
        JobList.Items.Clear();
        StepsPane.SetReadableText(Ar.Action.Run.Steps.Empty);
        ShowStatus(Ar.Action.Run.Loading);

        try
        {
            var run = await Context.Runner
                .RunAsync(
                    ActionOperations.Run,
                    token => Context.Actions.GetRunAsync(_parameter.Owner, _parameter.Name, _parameter.RunId, token),
                    ct)
                .ConfigureAwait(true);

            ShowRun(run);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            MetadataPane.SetReadableText(Ar.Action.Run.Error.NotFound);
            ShowStatus(Ar.Action.Run.Error.NotFound);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Action.Run.Error.NotFound, AnnouncementPriority.Assertive));
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void ShowRun(WorkflowRunDetail run)
    {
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
        }

        var loaded = Strings.Format(Ar.Action.Run.Loaded, Bidi.Isolate(NumberText.Format(run.RunNumber)));
        ShowStatus(loaded);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(loaded, AnnouncementPriority.Polite));
    }

    private void OnJobSelected(object sender, SelectionChangedEventArgs e)
    {
        if (JobList.SelectedItem is not JobRow row)
        {
            return;
        }

        StepsPane.SetReadableText(ActionText.StepsText(row.Job));
        ShowStatus(row.ToString());
        Context.RecordFocus(ActionText.JobFocusId(row.Job.Id));
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        StepsPane.SetReadableText(string.Empty);
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadRunAsync(CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One job. Its text is the sentence a reader hears.</summary>
    private sealed class JobRow
    {
        public JobRow(WorkflowJob job) => Job = job;

        public WorkflowJob Job { get; }

        public override string ToString() => ActionText.DescribeJob(Job);
    }
}
