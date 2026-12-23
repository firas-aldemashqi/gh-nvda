using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Wiki;

namespace GhNvda.App.Screens.Wiki;

/// <summary>
/// One repository's wiki, read and written for real.
///
/// Every page in the list is a page in the repository's wiki, every page shown is that page's own Markdown,
/// and the three writes change GitHub's wiki repository through a git push. After a write the screen shows
/// what GitHub holds afterwards, not what the app sent.
///
/// The screen never leaves a reader at a dead end. When there is no wiki to work on, it says which of the
/// three reasons it is and offers the one action that fixes it: create the first page on GitHub, switch the
/// wiki on in the repository's settings, or open the repository. When a push is refused because someone else
/// wrote first, it says so, shows the pages as they are now, and keeps the text so the reader can try again.
/// </summary>
public partial class WikiPageView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly WikiParameter? _repository;
    private bool _busy;
    private bool _suppressSelection;
    private bool _editing;
    private bool _creating;
    private WikiSnapshot? _snapshot;
    private string? _unavailableUrl;

    /// <summary>Creates the screen for one repository's wiki, or for no repository when the parameter is null.</summary>
    public WikiPageView(ScreenContext context, WikiParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Wiki.Page.Title;
        ListHeading.Text = Ar.Wiki.List.Title;
        BodyHeading.Text = Ar.Wiki.Page.Body.Title;
        EditorHeading.Text = Ar.Wiki.Editor.Title;
        HintText.Text = Ar.Wiki.Page.Hint;

        AutomationProperties.SetName(PagesList, Ar.Wiki.List.Title);
        AutomationProperties.SetName(BodyPane, Ar.Wiki.Page.Body.Title);
        AutomationProperties.SetName(AddressPane, Ar.Wiki.Page.Address);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(EditorBox, Ar.Wiki.Editor.Title);
        AutomationProperties.SetHelpText(EditorBox, Ar.Wiki.Editor.Hint);
        AutomationProperties.SetName(EditorNameBox, Ar.Wiki.Editor.NamePrompt);
        AutomationProperties.SetHelpText(EditorNameBox, Ar.Wiki.Editor.NameHint);

        SetLabel(OpenButton, Ar.Wiki.Page.Open);
        SetLabel(RefreshButton, Ar.Common.Refresh);
        SetLabel(NewButton, Ar.Wiki.New);
        SetLabel(EditButton, Ar.Wiki.Edit);
        SetLabel(DeleteButton, Ar.Wiki.Delete);
        SetLabel(SaveButton, Ar.Wiki.Save);
        SetLabel(CancelEditButton, Ar.Wiki.CancelEdit);

        RepositoryLineText.Text = repository is null ? string.Empty : WikiText.RepositoryLine(repository.FullName);

        OpenButton.Click += (_, _) => _ = OpenSelectedAsync();
        RefreshButton.Click += (_, _) => _ = RefreshAsync(SelectedPageName(), CancellationToken.None);
        NewButton.Click += (_, _) => StartNewPage();
        EditButton.Click += (_, _) => StartEditPage();
        DeleteButton.Click += (_, _) => _ = DeleteSelectedAsync();
        SaveButton.Click += (_, _) => _ = SaveAsync();
        CancelEditButton.Click += (_, _) => EndEditing();
        UnavailableButton.Click += (_, _) => OpenInBrowser(_unavailableUrl);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.WikiPage;

    /// <inheritdoc />
    public string AccessibleName => Ar.Wiki.Page.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.N, ModifierKeys.Control)] = Ar.Wiki.New,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_repository is null)
        {
            ShowWithoutRepository();
            return Task.CompletedTask;
        }

        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        // The first page GitHub creates is Home, so the screen opens on it when the wiki has one.
        return RefreshAsync(WikiParameter.DefaultPage, ct);
    }

    /// <summary>
    /// Reads the page list, and one page with it, from one clone. Every read and every write ends here, so
    /// the list and the page always describe the same state of the wiki.
    /// </summary>
    private async Task RefreshAsync(string? pageName, CancellationToken ct)
    {
        if (_busy || _repository is null || _context.IsDemoSession)
        {
            return;
        }

        _busy = true;
        SetControlsEnabled(false);
        ShowStatus(pageName is null ? Ar.Wiki.List.Loading : Ar.Wiki.Page.Loading);

        try
        {
            var snapshot = await _context.Runner
                .RunAsync(
                    WikiOperations.Pages,
                    token => _context.Wiki.GetSnapshotAsync(_repository.Owner, _repository.Name, pageName, token),
                    ct)
                .ConfigureAwait(true);

            ApplySnapshot(snapshot);
            ShowUnavailable(null);

            if (snapshot.Page is not null)
            {
                ShowPage(snapshot.Page);
                Announce(WikiText.Loaded(snapshot.Page.PageName));
            }
            else if (snapshot.IsEmpty)
            {
                BodyPane.SetReadableText(string.Empty);
                AddressPane.SetReadableText(string.Empty);
                ShowStatus(Ar.Wiki.List.Empty);
                Announce(WikiText.ListLoaded(0));
            }
            else if (!string.IsNullOrWhiteSpace(pageName))
            {
                // The name was asked for and the wiki no longer holds it: somebody deleted or renamed the
                // page between the list and this read. Saying so is better than showing an empty page.
                BodyPane.SetReadableText(Ar.Wiki.Page.Error.NotFound);
                AddressPane.SetReadableText(string.Empty);
                ShowStatus(Ar.Wiki.Page.Error.NotFound);
                AnnounceAssertive(Ar.Wiki.Page.Error.NotFound);
            }
            else
            {
                BodyPane.SetReadableText(string.Empty);
                AddressPane.SetReadableText(string.Empty);
                ShowStatus(WikiText.ListLoaded(snapshot.Pages.Count));
                Announce(WikiText.ListLoaded(snapshot.Pages.Count));
            }
        }
        catch (WikiUnavailableException failure)
        {
            ShowUnavailable(failure);
        }
        catch (GitHubException failure)
        {
            ShowFailure(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _busy = false;
            SetControlsEnabled(true);
        }
    }

    /// <summary>Opens the page the list has selected.</summary>
    private Task OpenSelectedAsync()
    {
        var pageName = SelectedPageName();

        if (pageName is null)
        {
            ShowStatus(Ar.Wiki.NoSelection);
            AnnounceAssertive(Ar.Wiki.NoSelection);
            PagesList.Focus();
            return Task.CompletedTask;
        }

        return RefreshAsync(pageName, CancellationToken.None);
    }

    /// <summary>
    /// Opens the editor on a page that does not exist yet. The name field is part of the editor here,
    /// because a create needs both a name and a text and asking for them in two windows loses the first.
    /// </summary>
    private void StartNewPage()
    {
        if (_repository is null || _context.IsDemoSession)
        {
            return;
        }

        _creating = true;
        _editing = true;

        EditorNameBox.Text = string.Empty;
        EditorNameBox.IsEnabled = true;
        EditorNameBox.Visibility = Visibility.Visible;
        EditorBox.Text = string.Empty;
        EditorPanel.Visibility = Visibility.Visible;

        ShowStatus(Ar.Wiki.Editor.NameHint);
        SetControlsEnabled(true);
        EditorNameBox.Focus();
    }

    /// <summary>Opens the editor on the page shown, holding its current text.</summary>
    private void StartEditPage()
    {
        if (_snapshot?.Page is not { } page)
        {
            ShowStatus(Ar.Wiki.NoSelection);
            AnnounceAssertive(Ar.Wiki.NoSelection);
            return;
        }

        _creating = false;
        _editing = true;

        EditorNameBox.Visibility = Visibility.Collapsed;
        EditorNameBox.IsEnabled = false;
        EditorBox.Text = page.Markdown;
        EditorPanel.Visibility = Visibility.Visible;

        ShowStatus(Ar.Wiki.Editor.Hint);
        SetControlsEnabled(true);
        EditorBox.Focus();
    }

    /// <summary>Closes the editor without writing anything.</summary>
    private void EndEditing()
    {
        _editing = false;
        _creating = false;
        EditorPanel.Visibility = Visibility.Collapsed;
        EditorBox.Text = string.Empty;
        SetControlsEnabled(true);
        PagesList.Focus();
    }

    /// <summary>
    /// Writes what the editor holds: a new page when the name field is part of the editor, the shown page
    /// otherwise. Nothing is assumed about the result: the snapshot that comes back is GitHub's own.
    /// </summary>
    private async Task SaveAsync()
    {
        if (_busy || _repository is null || !_editing)
        {
            return;
        }

        var text = EditorBox.Text;

        if (_creating)
        {
            var typed = EditorNameBox.Text.Trim();

            if (!GitWikiService.IsValidNewName(typed))
            {
                ShowStatus(Ar.Wiki.NameInvalid);
                AnnounceAssertive(Ar.Wiki.NameInvalid);
                EditorNameBox.Focus();
                return;
            }

            await WriteAsync(
                WikiOperations.PageCreate,
                (author, token) => _context.Wiki.CreatePageAsync(
                    _repository.Owner,
                    _repository.Name,
                    new WikiPageDraft(typed, text),
                    author,
                    token),
                _ => WikiText.Created(typed),
                keepEditingOnConflict: true).ConfigureAwait(true);

            return;
        }

        if (_snapshot?.Page is not { } page)
        {
            ShowStatus(Ar.Wiki.NoSelection);
            AnnounceAssertive(Ar.Wiki.NoSelection);
            return;
        }

        await WriteAsync(
            WikiOperations.PageUpdate,
            (author, token) => _context.Wiki.UpdatePageAsync(
                _repository.Owner,
                _repository.Name,
                new WikiPageEdit(page.PageName, text),
                author,
                token),
            _ => WikiText.Saved(page.PageName),
            keepEditingOnConflict: true).ConfigureAwait(true);
    }

    /// <summary>
    /// Deletes the page shown, after one question that names the page and the wiki and says the deletion
    /// cannot be undone. A wiki page that is gone is not in a recycle bin anywhere.
    /// </summary>
    private async Task DeleteSelectedAsync()
    {
        if (_busy || _repository is null || _context.IsDemoSession)
        {
            return;
        }

        if (_snapshot?.Page is not { } page)
        {
            ShowStatus(Ar.Wiki.NoSelection);
            AnnounceAssertive(Ar.Wiki.NoSelection);
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Wiki.Confirm.Delete.Title,
            WikiText.DeleteQuestion(page.PageName, _repository.FullName),
            Ar.Wiki.Delete);

        if (!confirmed)
        {
            ShowStatus(Ar.Device.Cancelled);
            return;
        }

        await WriteAsync(
            WikiOperations.PageDelete,
            (author, token) => _context.Wiki.DeletePageAsync(
                _repository.Owner,
                _repository.Name,
                page.PageName,
                author,
                token),
            _ => WikiText.Deleted(page.PageName),
            keepEditingOnConflict: false).ConfigureAwait(true);
    }

    /// <summary>
    /// Runs one write and turns its result into the screen's state. The three failures are separate because
    /// they ask different things of the reader: a name that is taken needs another name, a refused push needs
    /// a look at what changed, and a wiki that is not there needs one action on GitHub.
    /// </summary>
    private async Task WriteAsync(
        string operation,
        Func<WikiAuthor, CancellationToken, Task<WikiSnapshot>> write,
        Func<WikiSnapshot, string> successSentence,
        bool keepEditingOnConflict)
    {
        _busy = true;
        SetControlsEnabled(false);
        ShowStatus(Ar.Wiki.Editing);

        try
        {
            var author = new WikiAuthor(_context.Account?.Login ?? string.Empty);

            var snapshot = await _context.Runner
                .RunAsync(operation, token => write(author, token), CancellationToken.None)
                .ConfigureAwait(true);

            EndEditing();
            ApplySnapshot(snapshot);
            ShowUnavailable(null);

            if (snapshot.Page is not null)
            {
                ShowPage(snapshot.Page);
            }

            var sentence = successSentence(snapshot);
            ShowStatus(sentence);
            Announce(sentence);
        }
        catch (WikiPageExistsException failure)
        {
            if (failure.Snapshot is not null)
            {
                ApplySnapshot(failure.Snapshot);
            }

            var sentence = WikiText.Exists(failure.PageName);
            ShowStatus(sentence);
            AnnounceAssertive(sentence);
            EditorNameBox.Focus();
            EditorNameBox.SelectAll();
        }
        catch (WikiConflictException failure)
        {
            if (failure.Snapshot is not null)
            {
                ApplySnapshot(failure.Snapshot);
            }

            ShowStatus(WikiText.Conflict);
            AnnounceAssertive(WikiText.Conflict);

            if (!keepEditingOnConflict)
            {
                EndEditing();
            }
        }
        catch (WikiUnavailableException failure)
        {
            ShowUnavailable(failure);
        }
        catch (GitHubException failure)
        {
            ShowFailure(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _busy = false;
            SetControlsEnabled(true);
        }
    }

    /// <summary>Puts one reading of the wiki on the screen: the list, and the selection that goes with it.</summary>
    private void ApplySnapshot(WikiSnapshot snapshot)
    {
        _snapshot = snapshot;

        _suppressSelection = true;

        try
        {
            var keep = snapshot.Page?.PageName ?? SelectedPageName();

            PagesList.ItemsSource = snapshot.Pages;

            if (keep is not null)
            {
                PagesList.SelectedItem = snapshot.Pages
                    .FirstOrDefault(entry => string.Equals(entry.PageName, keep, StringComparison.OrdinalIgnoreCase));
            }

            if (PagesList.SelectedItem is null && snapshot.Pages.Count > 0 && snapshot.Page is null)
            {
                PagesList.SelectedItem = snapshot.Pages[0];
            }
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    /// <summary>Shows one page's Markdown, its address, and the sentence that says it was read.</summary>
    private void ShowPage(WikiPage page)
    {
        if (page.TooLarge)
        {
            // Nothing of a page this size is shown: the sentence carries the size and the address, so a
            // reader is never handed a part of a page as if it were the page.
            var sentence = WikiText.TooLarge(page.CharacterCount, page.WebUrl);
            BodyPane.SetReadableText(sentence);
            AddressPane.SetReadableText(WikiText.AddressLine(page.WebUrl));
            ShowStatus(sentence);
            return;
        }

        BodyPane.SetReadableText(string.IsNullOrWhiteSpace(page.Markdown) ? Ar.Wiki.Page.Body.Empty : page.Markdown);
        AddressPane.SetReadableText(WikiText.AddressLine(page.WebUrl));
        ShowStatus(WikiText.Loaded(page.PageName));
    }

    /// <summary>
    /// The one sentence and one action for a wiki that is not there, or null to put the screen back to
    /// normal when there is one.
    /// </summary>
    private void ShowUnavailable(WikiUnavailableException? failure)
    {
        if (failure is null)
        {
            UnavailablePanel.Visibility = Visibility.Collapsed;
            UnavailablePane.SetReadableText(string.Empty);
            UnavailableButton.Content = string.Empty;
            AutomationProperties.SetName(UnavailableButton, string.Empty);
            _unavailableUrl = null;
            SetControlsEnabled(true);
            return;
        }

        var sentence = failure.Reason switch
        {
            WikiUnavailableReason.NotInitialized => WikiText.Uninitialized,
            WikiUnavailableReason.Disabled => WikiText.Disabled,
            _ => WikiText.NotVisible,
        };

        var action = failure.Reason switch
        {
            WikiUnavailableReason.NotInitialized => Ar.Wiki.Uninitialized.Action,
            WikiUnavailableReason.Disabled => Ar.Wiki.Disabled.Action,
            _ => Ar.Wiki.NotVisible.Action,
        };

        _unavailableUrl = failure.ActionUrl;

        UnavailablePane.SetReadableText(sentence);
        SetLabel(UnavailableButton, action);
        UnavailablePanel.Visibility = Visibility.Visible;

        PagesList.ItemsSource = Array.Empty<WikiPageEntry>();
        BodyPane.SetReadableText(string.Empty);
        AddressPane.SetReadableText(string.Empty);
        ShowStatus(sentence);
        AnnounceAssertive(sentence);
        SetControlsEnabled(true);
    }

    private void ShowFailure(GitHubException failure)
    {
        var message = ErrorText.Body(failure.Error);
        BodyPane.SetReadableText(message);
        ShowStatus(message);
        AnnounceAssertive(message);
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
    }

    private void ShowWithoutRepository()
    {
        SetControlsEnabled(false);
        ShowStatus(Ar.Wiki.Page.NoRepository);
        Announce(Ar.Wiki.Page.NoRepository);
    }

    private void ShowDemoState()
    {
        SetControlsEnabled(false);
        HintText.Text = Ar.Wiki.Page.Demo;
        ShowStatus(Ar.Wiki.Page.Demo);
        Announce(Ar.Wiki.Page.Demo);
    }

    /// <summary>Every control that can reach GitHub is off while a call is in flight, and off without a repository.</summary>
    private void SetControlsEnabled(bool enabled)
    {
        var usable = enabled
            && !_busy
            && _repository is not null
            && !_context.IsDemoSession;

        var page = _snapshot?.Page;

        PagesList.IsEnabled = usable;
        OpenButton.IsEnabled = usable && page is not null;
        RefreshButton.IsEnabled = usable;
        NewButton.IsEnabled = usable;
        EditButton.IsEnabled = usable && page is not null && !_editing;
        DeleteButton.IsEnabled = usable && page is not null;
        SaveButton.IsEnabled = usable && _editing;
        CancelEditButton.IsEnabled = _editing;
        EditorBox.IsEnabled = _editing;
        EditorNameBox.IsEnabled = _editing && _creating;
        UnavailableButton.IsEnabled = _unavailableUrl is not null;
    }

    private string? SelectedPageName() =>
        PagesList.SelectedItem is WikiPageEntry entry ? entry.PageName : _snapshot?.Page?.PageName;

    private void OnPageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection || _busy || _repository is null || _context.IsDemoSession)
        {
            return;
        }

        if (PagesList.SelectedItem is WikiPageEntry entry
            && !string.Equals(entry.PageName, _snapshot?.Page?.PageName, StringComparison.OrdinalIgnoreCase))
        {
            _ = RefreshAsync(entry.PageName, CancellationToken.None);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && PagesList.IsKeyboardFocusWithin)
        {
            // Enter in the list opens the row it is on; it never sends anything.
            e.Handled = true;
            _ = OpenSelectedAsync();
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
        {
            return;
        }

        if (e.Key == Key.R)
        {
            e.Handled = true;
            _ = RefreshAsync(SelectedPageName(), CancellationToken.None);
        }
        else if (e.Key == Key.N)
        {
            e.Handled = true;
            StartNewPage();
        }
    }

    /// <summary>
    /// Opens one address in the reader's own browser. The three "no wiki here" actions are the only addresses
    /// this screen opens: everything else it reads and writes itself.
    /// </summary>
    private void OpenInBrowser(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            var sentence = WikiText.BrowserFailed(url);
            ShowStatus(sentence);
            AnnounceAssertive(sentence);
        }
    }

    /// <summary>One label, its content and its accessible name, so a control is never named twice differently.</summary>
    private static void SetLabel(Button button, string text)
    {
        button.Content = text;
        AutomationProperties.SetName(button, text);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));
}
