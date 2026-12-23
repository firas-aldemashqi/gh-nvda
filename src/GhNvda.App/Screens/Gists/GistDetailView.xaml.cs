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
using GhNvda.Services.Gists;

namespace GhNvda.App.Screens.Gists;

/// <summary>
/// One gist: what it is, its files one at a time with their text, and the edit panel that changes its
/// description or one file's text.
///
/// The edit panel is inside this screen rather than a screen of its own, because a gist is one small object
/// and its edit is two fields. What the panel does follows the app's rule for every write:
///   it opens with the gist's current text in its fields, and nothing is sent while it is open;
///   it sends only what actually changed, so saving a description cannot rewrite a file;
///   it asks its question first, naming the gist and what will change;
///   a success is one Arabic sentence, and the gist is then re-read so the reader hears what is on GitHub;
///   a failure says nothing changed and keeps every character that was typed.
///
/// A file GitHub reports as truncated is never edited here: the app did not read the whole file, so writing
/// the part it read would delete the rest of it.
/// </summary>
public partial class GistDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly GistDetailParameter _gist;
    private GistDetail? _detail;
    private bool _busy;
    private bool _editing;

    /// <summary>Creates the screen for one gist.</summary>
    public GistDetailView(ScreenContext context, GistDetailParameter gist)
    {
        _context = context;
        _gist = gist;

        InitializeComponent();

        FilesHeading.Text = Ar.Gist.View.Files.Title;
        EditTitle.Text = Ar.Gist.View.Edit;
        EditHint.Text = Ar.Gist.View.EditHint;
        DescriptionLabel.Text = Ar.Gist.View.Description.Label;
        FileNameLabel.Text = Ar.Gist.View.FileName.Label;
        ContentLabel.Text = Ar.Gist.View.File.Content;

        AutomationProperties.SetName(MetadataPane, Ar.Gist.View.Title);
        AutomationProperties.SetName(FileList, Ar.Gist.View.Files.Title);
        AutomationProperties.SetName(FileContentPane, Ar.Gist.View.File.Content);
        AutomationProperties.SetName(DescriptionBox, Ar.Gist.View.Description.Label);
        AutomationProperties.SetHelpText(DescriptionBox, Ar.Gist.View.Description.Hint);
        AutomationProperties.SetName(FileNamePane, Ar.Gist.View.FileName.Label);
        AutomationProperties.SetName(ContentBox, Ar.Gist.View.File.Content);
        AutomationProperties.SetHelpText(ContentBox, Ar.Gist.View.File.Hint);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        EditButton.Content = Ar.Gist.View.Edit;
        AutomationProperties.SetName(EditButton, Ar.Gist.View.Edit);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        SaveButton.Content = Ar.Gist.View.Save;
        AutomationProperties.SetName(SaveButton, Ar.Gist.View.Save);

        CancelButton.Content = Ar.Gist.View.Cancel;
        AutomationProperties.SetName(CancelButton, Ar.Gist.View.Cancel);

        HintText.Text = Ar.Gist.View.Hint;

        FileList.SelectionChanged += OnFileSelected;
        EditButton.Click += (_, _) => BeginEdit();
        CancelButton.Click += (_, _) => CancelEdit();
        SaveButton.Click += (_, _) => _ = SaveAsync();
        RefreshButton.Click += (_, _) => _ = ReloadAsync(CancellationToken.None, announce: true, selectFile: null);

        SetWritesEnabled();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.GistDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Gist.View.Title;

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
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        if (!_gist.IsComplete)
        {
            ShowNotFound();
            return Task.CompletedTask;
        }

        return ReloadAsync(ct, announce: true, selectFile: null);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        switch (elementId)
        {
            case "meta":
                return MetadataPane.Focus();

            case "files":
                return FileList.Focus();
        }

        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("gistFile:", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(elementId["gistFile:".Length..], out var index))
        {
            return false;
        }

        if (_detail is null || index < 0 || index >= _detail.Files.Count)
        {
            return false;
        }

        FileList.SelectedIndex = index;
        FileList.ScrollIntoView(FileList.Items[index]);
        FileList.UpdateLayout();

        if (FileList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
        {
            return item.Focus();
        }

        return FileList.Focus();
    }

    private async Task ReloadAsync(CancellationToken ct, bool announce, int? selectFile)
    {
        MetadataPane.SetReadableText(Ar.Gist.View.Loading);

        try
        {
            var detail = await _context.Runner
                .RunAsync(
                    GistOperations.Detail,
                    token => _context.Gists.GetGistAsync(_gist.GistId, token),
                    ct)
                .ConfigureAwait(true);

            Fill(detail, selectFile);

            if (announce)
            {
                var sentence = Ar.Gist.View.Loaded;
                ShowStatus(sentence);
                Announce(sentence);
            }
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

    private void Fill(GistDetail detail, int? selectFile)
    {
        var previous = FileList.SelectedIndex;
        _detail = detail;

        HeadingText.Text = string.IsNullOrWhiteSpace(detail.Description)
            ? Ar.Gist.List.Item.NoDescription
            : Bidi.Isolate(detail.Description);

        MetadataPane.SetReadableText(string.Join(Environment.NewLine, GistText.MetadataLines(detail)));

        FileList.Items.Clear();

        for (var index = 0; index < detail.Files.Count; index++)
        {
            var file = detail.Files[index];
            FileList.Items.Add(new FileRow(
                Bidi.Isolate(file.Name),
                GistText.FileNote(file),
                Array.Empty<string>(),
                GistText.DescribeFile(index + 1, file),
                file));
        }

        if (detail.Files.Count == 0)
        {
            FileList.Visibility = Visibility.Collapsed;
            FileContentPane.SetReadableText(Ar.Gist.View.Files.Empty);
        }
        else
        {
            FileList.Visibility = Visibility.Visible;

            var wanted = selectFile ?? (previous >= 0 ? previous : 0);
            FileList.SelectedIndex = Math.Clamp(wanted, 0, detail.Files.Count - 1);
        }

        SetWritesEnabled();
    }

    private void ShowNotFound()
    {
        _detail = null;
        MetadataPane.SetReadableText(Ar.Gist.View.Error.NotFound);
        ShowStatus(Ar.Gist.View.Error.NotFound);
        FileList.Items.Clear();
        FileContentPane.SetReadableText(string.Empty);
        SetWritesEnabled();
        AnnounceAssertive(Ar.Gist.View.Error.NotFound);
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.Gist.View.Demo);
        ShowStatus(Ar.Gist.View.Demo);
        HintText.Text = Ar.Gist.View.Demo;
        SetWritesEnabled();
        Announce(Ar.Gist.View.Demo);
    }

    private void OnFileSelected(object sender, SelectionChangedEventArgs e)
    {
        if (FileList.SelectedItem is not FileRow row)
        {
            FileContentPane.SetReadableText(string.Empty);
            SetWritesEnabled();
            return;
        }

        FileContentPane.SetReadableText(FileText(row.File));
        _context.RecordFocus(GistText.FileFocusId(FileList.SelectedIndex));
        SetWritesEnabled();
    }

    /// <summary>
    /// The text of one file, with the one substitution the screen makes: a file GitHub truncated is not shown
    /// as if it were whole, and its address is given instead.
    /// </summary>
    private static string FileText(GistFile file)
    {
        if (file.Truncated)
        {
            return Ar.Gist.View.File.Truncated + Environment.NewLine + Bidi.Isolate(file.RawUrl ?? string.Empty);
        }

        return string.IsNullOrEmpty(file.Content) ? Ar.Gist.View.File.Missing : file.Content;
    }

    /// <summary>
    /// Opens the edit panel with the gist's current description and the selected file's text in it. Nothing is
    /// sent. The file this panel edits is the one selected when it opened, so a reader who arrows through the
    /// list cannot change which file a save writes.
    /// </summary>
    private void BeginEdit()
    {
        if (_busy || _detail is null)
        {
            return;
        }

        _editing = true;
        DescriptionBox.Text = _detail.Description;
        FileNamePane.SetReadableText(Ar.Gist.View.FileName.None);
        ContentBox.Text = string.Empty;

        if (FileList.SelectedItem is FileRow row)
        {
            FileNamePane.SetReadableText(Bidi.Isolate(row.File.Name));
            ContentBox.Text = row.File.Content;

            if (row.File.Truncated)
            {
                // The app read only a part of this file, so writing back what it read would delete the rest.
                ContentBox.IsEnabled = false;
                ShowStatus(Ar.Gist.View.File.Truncated);
            }
        }

        EditPanel.Visibility = Visibility.Visible;
        DescriptionBox.Focus();
        DescriptionBox.CaretIndex = 0;
        ShowStatus(Ar.Gist.View.EditHint);
        SetWritesEnabled();
    }

    private void CancelEdit()
    {
        _editing = false;
        DescriptionBox.Text = string.Empty;
        ContentBox.Text = string.Empty;
        ContentBox.IsEnabled = true;
        FileNamePane.SetReadableText(string.Empty);
        EditPanel.Visibility = Visibility.Collapsed;
        EditButton.Focus();
        ShowStatus(Ar.Gist.View.Hint);
        SetWritesEnabled();
    }

    private async Task SaveAsync()
    {
        if (_busy || _detail is null || !_editing)
        {
            return;
        }

        var row = FileList.SelectedItem as FileRow;
        var fileName = row?.File.Name;
        var description = DescriptionBox.Text;
        var content = ContentBox.IsEnabled ? ContentBox.Text : null;

        var descriptionChanges = !string.Equals(description, _detail.Description, StringComparison.Ordinal);
        var contentChanges = content is not null
            && row is not null
            && !row.File.Truncated
            && !string.Equals(content, row.File.Content, StringComparison.Ordinal);

        if (!descriptionChanges && !contentChanges)
        {
            // Nothing is sent: there is no change to save.
            ShowStatus(Ar.Gist.Write.NothingChanged);
            AnnounceAssertive(Ar.Gist.Write.NothingChanged);
            return;
        }

        if (contentChanges && string.IsNullOrWhiteSpace(content))
        {
            ShowStatus(Ar.Gist.Write.NoContent);
            AnnounceAssertive(Ar.Gist.Write.NoContent);
            ContentBox.Focus();
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Gist.Write.ConfirmUpdate,
            GistText.ConfirmUpdate(_gist.GistId, descriptionChanges, contentChanges ? fileName : null),
            Ar.Gist.View.Save);

        if (!confirmed)
        {
            SaveButton.Focus();
            return;
        }

        var edit = new GistEdit(
            _gist.GistId,
            descriptionChanges ? description : null,
            contentChanges ? fileName : null,
            contentChanges ? content : null);

        _busy = true;
        SetWritesEnabled();
        ShowStatus(Ar.Gist.Write.Sending);

        try
        {
            await _context.Runner
                .RunAsync(
                    GistOperations.Update,
                    token => _context.Gists.UpdateGistAsync(edit, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var sentence = GistText.Updated(_gist.GistId);
            AnnounceAssertive(sentence);

            _editing = false;
            DescriptionBox.Text = string.Empty;
            ContentBox.Text = string.Empty;
            ContentBox.IsEnabled = true;
            FileNamePane.SetReadableText(string.Empty);
            EditPanel.Visibility = Visibility.Collapsed;

            await ReloadAsync(CancellationToken.None, announce: false, selectFile: FileList.SelectedIndex)
                .ConfigureAwait(true);

            ShowStatus(sentence);
        }
        catch (GitHubException failure)
        {
            var message = GistText.UpdateFailed(failure.Error);
            ShowStatus(message);
            AnnounceAssertive(message);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            SaveButton.Focus();
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _busy = false;
            SetWritesEnabled();
        }
    }

    private void SetWritesEnabled()
    {
        var writable = !_busy && _detail is not null && !_context.IsDemoSession;

        EditButton.IsEnabled = writable && !_editing;
        RefreshButton.IsEnabled = !_busy;
        SaveButton.IsEnabled = writable;
        CancelButton.IsEnabled = !_busy;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = ReloadAsync(CancellationToken.None, announce: true, selectFile: null);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>One file row: its name, the sentence about a truncated file when there is one, and its text.</summary>
    private sealed class FileRow
    {
        public FileRow(
            string title,
            string metadata,
            IReadOnlyList<string> badges,
            string spoken,
            GistFile file)
        {
            Title = title;
            Metadata = metadata;
            Badges = badges;
            Spoken = spoken;
            File = file;
        }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public GistFile File { get; }
    }
}
