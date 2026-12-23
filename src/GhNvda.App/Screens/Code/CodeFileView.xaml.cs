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
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Assistant;
using GhNvda.Services.Code;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// One file, read-only, at one branch. The heading is the file's own name and the metadata block says
/// where the file is, how big it is and which commit touched it last, so a reader always knows what it
/// is looking at before the text starts.
///
/// A file that has no text to show is said so in one Arabic sentence and never filled with something
/// else: GitHub reports binary files and files past the app's limit, and both are reported with their
/// size rather than with half their content.
/// </summary>
public partial class CodeFileView : UserControl, IScreen, IFocusTarget, IAssistantContextSource
{
    private readonly CodeFileParameter _parameter;
    private CodeFile? _file;

    /// <summary>Creates the screen for one file.</summary>
    public CodeFileView(ScreenContext context, CodeFileParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        TitleText.Text = Bidi.Isolate(FileName(parameter.Path));
        ContentTitleText.Text = Ar.Code.File.Content;

        AutomationProperties.SetName(MetadataPane, Ar.Code.File.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Code.File.Hint.Read);
        AutomationProperties.SetName(ContentPane, Ar.Code.File.Content);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        OpenCommitButton.Content = Ar.Code.File.OpenCommit;
        AutomationProperties.SetName(OpenCommitButton, Ar.Code.File.OpenCommit);
        OpenCommitButton.Click += (_, _) => OpenCommit();

        EditButton.Content = Ar.Code.File.Edit;
        AutomationProperties.SetName(EditButton, Ar.Code.File.Edit);
        EditButton.Click += (_, _) => OpenEditor();

        HistoryButton.Content = Ar.Code.History.Open;
        AutomationProperties.SetName(HistoryButton, Ar.Code.History.Open);
        HistoryButton.Click += (_, _) => OpenHistory();

        BlameButton.Content = Ar.Code.Blame.Open;
        AutomationProperties.SetName(BlameButton, Ar.Code.Blame.Open);
        BlameButton.Click += (_, _) => OpenBlame();
    }

    /// <summary>
    /// The file's own text, for the assistant's "explain this file". Null when the file has no text to
    /// send, so the action says there is nothing to work on instead of sending a sentence about it.
    /// </summary>
    public AssistantContext? CurrentContext => _file is { State: CodeFileState.Text } file
        && !string.IsNullOrWhiteSpace(file.Text)
            ? new AssistantContext(AssistantContextKind.File, _parameter.Path, file.Text)
            : null;

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.CodeFile;

    /// <inheritdoc />
    public string AccessibleName => Ar.Code.File.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.E, ModifierKeys.Control)] = Ar.Code.File.Edit,
        [new KeyGesture(Key.H, ModifierKeys.Control)] = Ar.Code.History.Open,
        [new KeyGesture(Key.B, ModifierKeys.Control)] = Ar.Code.Blame.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadFileAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.Equals(elementId, CodeText.FileFocusId(_parameter.Path), StringComparison.Ordinal))
        {
            ContentPane.Focus();
            return true;
        }

        return false;
    }

    private async Task LoadFileAsync(CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Code.File.Loading);
        ContentPane.SetReadableText(string.Empty);
        OpenCommitButton.Visibility = Visibility.Collapsed;
        EditButton.Visibility = Visibility.Collapsed;
        HistoryButton.Visibility = Visibility.Collapsed;
        BlameButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Code.File.Loading);

        try
        {
            var file = await Context.Runner
                .RunAsync(
                    CodeOperations.File,
                    token => Context.Code.GetFileAsync(_parameter.Owner, _parameter.Name, _parameter.Branch, _parameter.Path, token),
                    ct)
                .ConfigureAwait(true);

            if (file is null)
            {
                ShowNotFound();
                return;
            }

            ShowFile(file);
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

    private void ShowFile(CodeFile file)
    {
        _file = file;

        MetadataPane.SetReadableText(string.Join(Environment.NewLine, CodeText.FileMetadataLines(file)));

        ContentPane.SetReadableText(file.State == CodeFileState.Text
            ? file.Text
            : CodeText.FileStateSentence(file));

        OpenCommitButton.Visibility = file.LastCommit is null ? Visibility.Collapsed : Visibility.Visible;

        // Editing is offered only for a file the app read as text: a binary or oversized file has no
        // editable content, and offering the step would only end in a refusal.
        EditButton.Visibility = file.State == CodeFileState.Text ? Visibility.Visible : Visibility.Collapsed;

        // The history is about the path, so it is offered whatever the file holds: a binary file has a
        // history too. The blame is about lines, so it is offered only for a file the app can read.
        HistoryButton.Visibility = Visibility.Visible;
        BlameButton.Visibility = file.State == CodeFileState.Text ? Visibility.Visible : Visibility.Collapsed;

        // Recorded on the entry, so a back step from the commit screen lands on this file again.
        Context.RecordFocus(CodeText.FileFocusId(file.Path));

        var loaded = Strings.Format(Ar.Code.File.Loaded, Bidi.Isolate(file.Path));
        ShowStatus(loaded);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(loaded, AnnouncementPriority.Polite));
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Code.File.Error.NotFound);
        ContentPane.SetReadableText(string.Empty);
        OpenCommitButton.Visibility = Visibility.Collapsed;
        EditButton.Visibility = Visibility.Collapsed;
        HistoryButton.Visibility = Visibility.Collapsed;
        BlameButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Code.File.Error.NotFound);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.File.Error.NotFound, AnnouncementPriority.Assertive));
    }

    private void OpenCommit()
    {
        if (_file?.LastCommit is not { } commit)
        {
            return;
        }

        var parameter = new CommitParameter(_parameter.Owner, _parameter.Name, commit.Sha);
        var entry = new NavigationEntry(ScreenIds.Commit, ShellRegionId.Detail, Ar.Code.Commit.Title, parameter);
        _ = Context.Navigate(entry);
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
            _ = LoadFileAsync(CancellationToken.None);
            return;
        }

        if (e.Key == Key.E
            && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control
            && EditButton.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            OpenEditor();
            return;
        }

        if (e.Key == Key.H
            && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control
            && HistoryButton.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            OpenHistory();
            return;
        }

        if (e.Key == Key.B
            && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control
            && BlameButton.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            OpenBlame();
        }
    }

    /// <summary>
    /// Opens this file's history: every commit that touched its path, newest first, in this region so the
    /// reader can walk back to the file with one step.
    /// </summary>
    private void OpenHistory()
    {
        var path = _file?.Path ?? _parameter.Path;
        var branch = _file?.Branch ?? _parameter.Branch;
        var parameter = new CommitListParameter(_parameter.Owner, _parameter.Name, branch, path);
        var entry = new NavigationEntry(ScreenIds.CodeCommits, ShellRegionId.Detail, Ar.Code.History.Title, parameter);
        _ = Context.Navigate(entry);
    }

    /// <summary>Opens this file's blame: every line with the commit that last changed it.</summary>
    private void OpenBlame()
    {
        if (_file is null || _file.State != CodeFileState.Text)
        {
            return;
        }

        var parameter = new BlameParameter(_parameter.Owner, _parameter.Name, _file.Path, _file.Branch);
        var entry = new NavigationEntry(ScreenIds.CodeBlame, ShellRegionId.Detail, Ar.Code.Blame.Title, parameter);
        _ = Context.Navigate(entry);
    }

    /// <summary>
    /// Opens the editing step for this file. It is a separate screen on purpose: the read-only screen
    /// holds no write path, and reaching the editor is a deliberate step of its own.
    /// </summary>
    private void OpenEditor()
    {
        if (_file is null || _file.State != CodeFileState.Text)
        {
            return;
        }

        var parameter = new CodeEditParameter(_parameter.Owner, _parameter.Name, _file.Path, _file.Branch);
        var entry = new NavigationEntry(ScreenIds.CodeEdit, ShellRegionId.Detail, Ar.Code.Edit.Title, parameter);
        _ = Context.Navigate(entry);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>The file's own name: the last segment of its path, exactly as GitHub writes it.</summary>
    private static string FileName(string path)
    {
        var cut = path.LastIndexOf('/');
        return cut < 0 ? path : path[(cut + 1)..];
    }
}
