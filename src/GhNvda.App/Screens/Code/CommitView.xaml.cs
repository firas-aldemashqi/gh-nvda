using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Screens.Assistant;
using GhNvda.Contracts.Abstractions;
using GhNvda.App.Shell;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Assistant;
using GhNvda.Services.Code;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// One commit: what it says, who wrote it, every file it changed, and the unified diff of the file the
/// reader is on. The diff goes through the tree's <c>DiffPane</c>, so every line arrives numbered with a
/// marker and nothing is drawn in columns.
///
/// GitHub sends no hunks for a binary file or for a diff it considers too large. That is said in one
/// Arabic sentence in the diff pane rather than shown as an empty box.
/// </summary>
public partial class CommitView : UserControl, IScreen, IFocusTarget, IAssistantContextSource
{
    private readonly CommitParameter _parameter;

    /// <summary>Creates the screen for one commit.</summary>
    public CommitView(ScreenContext context, CommitParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        MessageTitleText.Text = Ar.Code.Commit.Message;
        FilesTitleText.Text = Ar.Code.Commit.Files;
        DiffTitleText.Text = Ar.Code.Commit.Diff.Title;

        AutomationProperties.SetName(MetadataPane, Ar.Code.Commit.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Code.Commit.Hint.Read);
        AutomationProperties.SetName(MessagePane, Ar.Code.Commit.Message);
        AutomationProperties.SetName(FileList, Ar.Code.Commit.Files);
        AutomationProperties.SetHelpText(FileList, Ar.Code.Commit.Diff.Hint);
        AutomationProperties.SetName(DiffView, Ar.Code.Commit.Diff.Title);
        AutomationProperties.SetHelpText(DiffView, Ar.Code.Commit.Diff.Hint);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        FileList.SelectionChanged += OnFileSelected;
    }

    /// <summary>
    /// The diff as it is on screen, for the assistant's summary and commit-message actions. The pane's
    /// own text is used so what is sent is exactly what the reader can read.
    /// </summary>
    public AssistantContext? CurrentContext => string.IsNullOrWhiteSpace(DiffView.Text)
        ? null
        : new AssistantContext(AssistantContextKind.Diff, _parameter.Sha, DiffView.Text);

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.Commit;

    /// <inheritdoc />
    public string AccessibleName => Ar.Code.Commit.Title;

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

        return LoadCommitAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("file:", StringComparison.Ordinal))
        {
            return false;
        }

        var text = elementId["file:".Length..];

        if (!int.TryParse(text, out var index) || index < 0 || index >= FileList.Items.Count)
        {
            return false;
        }

        FileList.SelectedIndex = index;
        FileList.ScrollIntoView(FileList.Items[index]);
        FileList.UpdateLayout();

        return FileList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
            ? item.Focus()
            : FileList.Focus();
    }

    private async Task LoadCommitAsync(CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Code.Commit.Loading);
        MessagePane.SetReadableText(string.Empty);
        FileList.Items.Clear();
        DiffView.SetReadableText(string.Empty);
        ShowStatus(Ar.Code.Commit.Loading);

        try
        {
            var commit = await Context.Runner
                .RunAsync(
                    CodeOperations.Commit,
                    token => Context.Code.GetCommitAsync(_parameter.Owner, _parameter.Name, _parameter.Sha, token),
                    ct)
                .ConfigureAwait(true);

            if (commit is null)
            {
                ShowNotFound();
                return;
            }

            ShowCommit(commit);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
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

    private void ShowCommit(CommitDetail commit)
    {
        TitleText.Text = CodeText.CommitTitle(commit);
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, CodeText.CommitMetadataLines(commit)));
        MessagePane.SetReadableText(commit.Message.Length == 0 ? Ar.Common.None : commit.Message);

        foreach (var file in commit.Files)
        {
            FileList.Items.Add(new ChangedFileRow(file));
        }

        if (commit.Files.Count == 0)
        {
            DiffView.SetReadableText(Ar.Code.Commit.NoFiles);
        }
        else
        {
            FileList.SelectedIndex = 0;
        }

        var loaded = Strings.Format(Ar.Code.Commit.Loaded, Bidi.Isolate(commit.Sha));
        ShowStatus(loaded);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(loaded, AnnouncementPriority.Polite));
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Code.Commit.Error.NotFound);
        DiffView.SetReadableText(string.Empty);
        ShowStatus(Ar.Code.Commit.Error.NotFound);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Commit.Error.NotFound, AnnouncementPriority.Assertive));
    }

    private void OnFileSelected(object sender, SelectionChangedEventArgs e)
    {
        if (FileList.SelectedItem is not ChangedFileRow row)
        {
            return;
        }

        var diff = CodeText.UnifiedDiff(row.File);

        if (diff.Length == 0)
        {
            DiffView.SetReadableText(Ar.Code.Commit.Diff.Empty);
        }
        else
        {
            DiffView.SetDiff(diff);
        }

        ShowStatus(row.ToString());
        Context.RecordFocus(CodeText.CommitFocusId(FileList.SelectedIndex));
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadCommitAsync(CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One changed file. Its text is the sentence a reader hears.</summary>
    private sealed class ChangedFileRow
    {
        public ChangedFileRow(ChangedFile file) => File = file;

        public ChangedFile File { get; }

        public override string ToString() => CodeText.DescribeChangedFile(File);
    }
}
