using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Accessibility;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Code;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// One file being edited, in two steps that live in one screen so the text cannot be lost between them:
/// the editor, then a review that shows the diff of exactly what will be committed.
///
/// The safety properties this screen carries:
///   reading is not writing. This is the only screen in the app that holds <see cref="ICodeEditService"/>,
///   the only one with a commit call, and it is reached from the read-only file screen by a deliberate
///   button or keystroke, never by opening a file;
///   nothing is written before the diff was shown. The commit button is enabled by
///   <see cref="FileEditDraft.Readiness"/> alone, and that answer requires the diff to have been
///   displayed and focused and a message to exist;
///   what was reviewed is what is sent: the branch, the path and the blob hash come from the read that
///   produced the text, so the commit lands where the reader looked.
///
/// Everything a reader needs to know about the editor is spoken: the file's name is the heading, the
/// position field carries the line and the column, the modified state is a sentence in the same field,
/// and the line is announced when it changes.
/// </summary>
public partial class CodeEditView : UserControl, IScreen, IFocusTarget
{
    private readonly CodeEditParameter _parameter;

    private FileEditDraft? _draft;
    private bool _suppressTextChanged;
    private bool _reviewing;
    private bool _loading;
    private bool _modifiedAnnounced;
    private int _lastLine = -1;

    /// <summary>Creates the editing screen for one file at one branch.</summary>
    public CodeEditView(ScreenContext context, CodeEditParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(parameter);

        Context = context;
        _parameter = parameter;

        InitializeComponent();

        // Nothing is editable until a file was actually read: a keystroke before the load would land in
        // a field that is about to be replaced by the file's own text.
        Editor.IsReadOnly = true;

        TitleText.Text = CodeEditText.Heading(parameter.Path);
        ContentTitleText.Text = Ar.Code.File.Content;
        ReviewTitleText.Text = Ar.Code.Review.Title;
        DiffTitleText.Text = Ar.Code.Commit.Diff.Title;
        MessageTitleText.Text = Ar.Code.Commit.Message;
        SummaryPane.SetReadableText(string.Empty);

        AutomationProperties.SetName(MetadataPane, Ar.Code.File.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Code.File.Hint.Read);
        AutomationProperties.SetName(Editor, Ar.Code.Edit.Content);
        AutomationProperties.SetHelpText(Editor, Ar.Code.Edit.Hint.Write);
        AutomationProperties.SetName(PositionPane, Ar.Code.Edit.Position);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(SummaryPane, Ar.Code.Review.Summary);
        AutomationProperties.SetHelpText(SummaryPane, Ar.Code.File.Hint.Read);
        AutomationProperties.SetName(DiffView, Ar.Code.Commit.Diff.Title);
        AutomationProperties.SetHelpText(DiffView, Ar.Code.Commit.Diff.Hint);
        AutomationProperties.SetName(MessageBox, Ar.Code.Commit.Message);
        AutomationProperties.SetHelpText(MessageBox, Ar.Code.Review.Message.Hint);
        AutomationProperties.SetName(ReviewStatusPane, Ar.A11y.Landmark.Status);

        ReviewButton.Content = Ar.Code.Edit.Review;
        AutomationProperties.SetName(ReviewButton, Ar.Code.Edit.Review);
        RestoreButton.Content = Ar.Code.Edit.Restore.Button;
        AutomationProperties.SetName(RestoreButton, Ar.Code.Edit.Restore.Button);
        CommitButton.Content = Ar.Code.Review.Commit;
        AutomationProperties.SetName(CommitButton, Ar.Code.Review.Commit);
        BackButton.Content = Ar.Code.Edit.Back;
        AutomationProperties.SetName(BackButton, Ar.Code.Edit.Back);

        ReviewButton.IsEnabled = false;
        RestoreButton.IsEnabled = false;
        CommitButton.IsEnabled = false;

        ReviewButton.Click += (_, _) => ShowReview();
        RestoreButton.Click += (_, _) => RestoreOriginal();
        CommitButton.Click += (_, _) => _ = CommitAsync();
        BackButton.Click += (_, _) => ShowEditing();
        Editor.TextChanged += OnEditorTextChanged;
        Editor.SelectionChanged += (_, _) => UpdatePosition(announce: true);
        DiffView.GotKeyboardFocus += (_, _) => OnDiffFocused();
        MessageBox.TextChanged += (_, _) => UpdateCommitButton();
    }

    /// <summary>The services this screen reads, including the only write path in the app.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.CodeEdit;

    /// <inheritdoc />
    public string AccessibleName => Ar.Code.Edit.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.Enter, ModifierKeys.Control)] = Ar.Code.Edit.Review,
        [new KeyGesture(Key.G, ModifierKeys.Control)] = Ar.Code.Edit.GoTo.Title,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadDraftAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("edit:", StringComparison.Ordinal))
        {
            return false;
        }

        if (_reviewing)
        {
            ShowEditing();
        }

        Editor.Focus();

        return Editor.IsKeyboardFocusWithin;
    }

    private async Task LoadDraftAsync(CancellationToken ct)
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        Editor.IsReadOnly = true;
        MetadataPane.SetReadableText(Ar.Code.Edit.Loading);
        PositionPane.SetReadableText(string.Empty);
        ShowStatus(Ar.Code.Edit.Loading);

        try
        {
            var draft = await Context.Runner
                .RunAsync(
                    CodeEditOperations.Open,
                    token => Context.Edits.OpenAsync(_parameter.Owner, _parameter.Name, _parameter.Branch, _parameter.Path, token),
                    ct)
                .ConfigureAwait(true);

            if (draft is null)
            {
                ShowNotFound();
                return;
            }

            ShowDraft(draft);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            Announce(Ar.Error.NotImplemented.Body, assertive: false);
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
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _loading = false;
        }
    }

    private void ShowDraft(FileDraft draft)
    {
        _draft = new FileEditDraft(draft);
        TitleText.Text = CodeEditText.Heading(draft.Path);
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, CodeEditText.DraftMetadataLines(draft)));

        if (!draft.IsEditable)
        {
            // A binary or oversized file is refused with its reason instead of opened as half a file.
            _suppressTextChanged = true;
            Editor.Text = string.Empty;
            _suppressTextChanged = false;
            Editor.IsReadOnly = true;
            var reason = CodeEditText.NotEditable(draft);
            PositionPane.SetReadableText(reason);
            ShowStatus(reason);
            Announce(reason, assertive: true);
            return;
        }

        _suppressTextChanged = true;
        Editor.Text = draft.Text;
        _suppressTextChanged = false;
        Editor.IsReadOnly = false;

        _lastLine = -1;
        _modifiedAnnounced = false;
        UpdatePosition(announce: false);
        UpdateButtons();
        Context.RecordFocus(EditFocusId(draft.Path));

        var loaded = Strings.Format(Ar.Code.Edit.Loaded, Bidi.Isolate(draft.Path));
        ShowStatus(loaded);
        Announce(loaded, assertive: false);
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Code.Edit.Error.NotFound);
        PositionPane.SetReadableText(string.Empty);
        ShowStatus(Ar.Code.Edit.Error.NotFound);
        Announce(Ar.Code.Edit.Error.NotFound, assertive: true);
    }

    private void ShowDemoState()
    {
        Editor.IsReadOnly = true;
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        ShowStatus(Ar.App.Demo.SignedOut);
        Announce(Ar.App.Demo.SignedOut, assertive: false);
    }

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressTextChanged || _draft is null)
        {
            return;
        }

        _draft.Text = Editor.Text;
        UpdatePosition(announce: true);
        UpdateButtons();

        if (_draft.IsModified && !_modifiedAnnounced)
        {
            _modifiedAnnounced = true;
            Announce(Ar.Code.Edit.Modified.Yes, assertive: false);
        }
        else if (!_draft.IsModified)
        {
            _modifiedAnnounced = false;
        }
    }

    /// <summary>
    /// Writes the caret's line and column and the modified state into the position field, and speaks the
    /// line when it changes. The field is not a live region: a reader hears the line once, not on every
    /// character, and the column is always available by stepping to the field.
    /// </summary>
    private void UpdatePosition(bool announce)
    {
        var index = Math.Max(Editor.CaretIndex, 0);
        var line = Editor.GetLineIndexFromCharacterIndex(index);

        if (line < 0)
        {
            line = 0;
        }

        var lineStart = Editor.GetCharacterIndexFromLineIndex(line);

        if (lineStart < 0)
        {
            lineStart = index;
        }

        var column = Math.Max(index - lineStart, 0) + 1;
        var modified = _draft?.IsModified ?? false;

        PositionPane.SetReadableText(
            CodeEditText.PositionLine(line + 1, column) + Environment.NewLine + CodeEditText.ModifiedLine(modified));

        if (announce && _draft is not null && line != _lastLine)
        {
            Announce(CodeEditText.PositionAnnouncement(line + 1), assertive: false);
        }

        _lastLine = line;
    }

    private void UpdateButtons()
    {
        var modified = _draft?.IsModified ?? false;

        ReviewButton.IsEnabled = modified && !_reviewing;
        RestoreButton.IsEnabled = modified && !_reviewing;
    }

    /// <summary>
    /// The deliberate step: nothing is committed from the editor, the review shows the diff first and
    /// puts focus in it, so a reader meets the change before the control that writes it.
    /// </summary>
    private void ShowReview()
    {
        if (_draft is null)
        {
            return;
        }

        if (!_draft.IsModified)
        {
            ShowStatus(Ar.Code.Edit.NoChange);
            Announce(Ar.Code.Edit.NoChange, assertive: false);
            return;
        }

        var diff = _draft.BuildDiff();

        if (diff.Count == 0)
        {
            ShowStatus(Ar.Code.Edit.NoChange);
            Announce(Ar.Code.Edit.NoChange, assertive: false);
            return;
        }

        _reviewing = true;
        EditPanel.Visibility = Visibility.Collapsed;
        ReviewPanel.Visibility = Visibility.Visible;
        ReviewPanel.UpdateLayout();

        SummaryPane.SetReadableText(string.Join(Environment.NewLine, CodeEditText.ReviewSummaryLines(_draft)));
        DiffView.SetDiffLines(diff);
        CommitButton.IsEnabled = false;
        ShowStatus(Ar.Code.Review.Hint.Read);

        DiffView.Focus();

        if (!DiffView.IsKeyboardFocusWithin)
        {
            FocusUtility.FocusFirst(ReviewPanel);
        }

        Announce(CodeEditText.CountsLine(_draft), assertive: false);
    }

    private void ShowEditing()
    {
        _reviewing = false;
        ReviewPanel.Visibility = Visibility.Collapsed;
        EditPanel.Visibility = Visibility.Visible;
        UpdateButtons();
        Editor.Focus();
        ShowStatus(CodeEditText.ModifiedLine(_draft?.IsModified ?? false));
    }

    /// <summary>
    /// Records that the diff was put in front of the reader. Until this happens the commit button stays
    /// disabled, whatever else is filled in.
    /// </summary>
    private void OnDiffFocused()
    {
        if (_draft is null)
        {
            return;
        }

        _draft.MarkDiffSeen();
        UpdateCommitButton();
    }

    private void UpdateCommitButton()
    {
        if (_draft is null || !_reviewing)
        {
            CommitButton.IsEnabled = false;
            return;
        }

        // The button is the only thing this decides. The sentence that says what is still missing is
        // already on the status line of the review step, and it is spoken when the button is pressed.
        CommitButton.IsEnabled = _draft.Readiness(MessageBox.Text) == CommitReadiness.Ready;
    }

    private async Task CommitAsync()
    {
        if (_draft is null)
        {
            return;
        }

        var message = MessageBox.Text.Trim();
        var readiness = _draft.Readiness(message);

        if (readiness != CommitReadiness.Ready)
        {
            var blocked = CodeEditText.ReadinessSentence(readiness);
            ShowStatus(blocked);
            Announce(blocked, assertive: true);
            UpdateCommitButton();
            return;
        }

        var request = new FileCommitRequest(
            _parameter.Owner,
            _parameter.Name,
            _draft.Original.Path,
            _draft.Original.Branch,
            _draft.Original.BlobSha,
            _draft.TextForCommit(),
            message);

        CommitButton.IsEnabled = false;
        BackButton.IsEnabled = false;
        ShowStatus(Ar.Code.Review.Committing);

        try
        {
            var result = await Context.Runner
                .RunAsync(CodeEditOperations.Commit, token => Context.Edits.CommitAsync(request, token), CancellationToken.None)
                .ConfigureAwait(true);

            if (result is null)
            {
                ShowStatus(Ar.Code.Review.Error.NoCommit);
                Announce(Ar.Code.Review.Error.NoCommit, assertive: true);
                BackButton.IsEnabled = true;
                UpdateCommitButton();
                return;
            }

            var sentence = CodeEditText.Committed(result);
            ShowStatus(sentence);
            Announce(sentence, assertive: false);

            // The file is read back from GitHub, so what the reader lands on is what the branch now holds.
            var file = new CodeFileParameter(_parameter.Owner, _parameter.Name, result.Path, result.Branch);
            var entry = new NavigationEntry(ScreenIds.CodeFile, ShellRegionId.Detail, Ar.Code.File.Title, file);
            await Context.Navigate(entry).ConfigureAwait(true);
        }
        catch (GitHubException failure) when (failure.Error.StatusCode == 409)
        {
            // GitHub refused the write because the file changed since it was read. Nothing is retried:
            // the same stale hash would be refused again, so the button stays off until the file is
            // opened again and read fresh.
            ShowStatus(Ar.Code.Review.Error.Conflict);
            Announce(Ar.Code.Review.Error.Conflict, assertive: true);
            BackButton.IsEnabled = true;
            CommitButton.IsEnabled = false;
        }
        catch (GitHubException failure)
        {
            var text = ErrorText.Body(failure.Error);
            ShowStatus(text);
            Announce(text, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            BackButton.IsEnabled = true;
            UpdateCommitButton();
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
            BackButton.IsEnabled = true;
            UpdateCommitButton();
        }
    }

    private void RestoreOriginal()
    {
        if (_draft is null || !_draft.IsModified)
        {
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Code.Edit.Restore.Title,
            Ar.Code.Edit.Restore.Question,
            Ar.Code.Edit.Restore.Button);

        if (!confirmed)
        {
            return;
        }

        _draft.Restore();
        _suppressTextChanged = true;
        Editor.Text = _draft.Original.Text;
        _suppressTextChanged = false;
        _modifiedAnnounced = false;
        _lastLine = -1;
        UpdatePosition(announce: false);
        UpdateButtons();

        var sentence = CodeEditText.ModifiedLine(modified: false);
        ShowStatus(sentence);
        Announce(sentence, assertive: false);
    }

    /// <summary>
    /// Moves the caret to a line the reader names. The answer is read with Latin digits, and a line typed
    /// with Arabic-Indic digits is accepted too: the keyboard is the reader's, the number is the app's.
    /// </summary>
    private void GoToLine()
    {
        if (_draft is null)
        {
            return;
        }

        var answer = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Code.Edit.GoTo.Title,
            Ar.Code.Edit.GoTo.Prompt,
            string.Empty);

        if (answer is null)
        {
            return;
        }

        var lines = LineDiff.SplitLines(Editor.Text).Count;

        if (!int.TryParse(NormalizeDigits(answer).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            || number < 1
            || number > lines)
        {
            ShowStatus(Ar.Code.Edit.GoTo.Invalid);
            Announce(Ar.Code.Edit.GoTo.Invalid, assertive: true);
            return;
        }

        Editor.Focus();
        var index = Editor.GetCharacterIndexFromLineIndex(number - 1);
        Editor.CaretIndex = index < 0 ? 0 : index;
        Editor.ScrollToLine(number - 1);
        UpdatePosition(announce: false);

        var moved = Strings.Format(Ar.Code.Edit.GoTo.Moved, NumberText.Format(number));
        ShowStatus(moved);
        Announce(moved, assertive: false);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;

        if (e.Key == Key.G && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            GoToLine();
            return;
        }

        if (e.Key == Key.Enter
            && (modifiers & ModifierKeys.Control) == ModifierKeys.Control
            && !_reviewing)
        {
            e.Handled = true;
            ShowReview();
        }
    }

    private void ShowStatus(string text)
    {
        if (_reviewing)
        {
            ReviewStatusPane.SetReadableText(text);
            return;
        }

        StatusPane.SetReadableText(text);
    }

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));

    /// <summary>The element id the shell restores focus to for one edited file.</summary>
    private static string EditFocusId(string path) => "edit:" + path;

    /// <summary>Turns Arabic-Indic digits into Latin ones, so a line number typed in either script is read.</summary>
    private static string NormalizeDigits(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);

        foreach (var character in value)
        {
            builder.Append(character switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (character - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (character - '\u06F0')),
                _ => character,
            });
        }

        return builder.ToString();
    }
}
