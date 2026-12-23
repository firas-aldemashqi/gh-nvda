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
/// One page of one repository's wiki, read-only.
///
/// The screen opens on GitHub's own first page name, <c>Home</c>, and reads whatever page name the reader
/// types after that. It shows the page's Markdown as text, the address of the page on GitHub, and two
/// sentences that say what this screen does not do: it cannot edit a page, because GitHub exposes no API for
/// wikis and an edit is a push to the wiki's own git repository, and it cannot list the pages, because a
/// listing exists only in that git tree.
///
/// Those two sentences are on the screen rather than in a manual, and there is no disabled edit button: a
/// control that cannot work is worse than a sentence that says why.
/// </summary>
public partial class WikiPageView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly WikiParameter? _repository;
    private bool _busy;

    /// <summary>Creates the screen for one repository's wiki, or for no repository when the parameter is null.</summary>
    public WikiPageView(ScreenContext context, WikiParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        TitleText.Text = Ar.Wiki.Page.Title;
        PageNameLabel.Text = Ar.Wiki.Page.Field;
        BodyHeading.Text = Ar.Wiki.Page.Body.Title;

        AutomationProperties.SetName(PageNameBox, Ar.Wiki.Page.Field);
        AutomationProperties.SetHelpText(PageNameBox, Ar.Wiki.Page.FieldHint);
        AutomationProperties.SetName(BodyPane, Ar.Wiki.Page.Body.Title);
        AutomationProperties.SetName(AddressPane, Ar.Wiki.Page.Address);
        AutomationProperties.SetName(LimitsPane, Ar.Wiki.Page.Limits);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        OpenButton.Content = Ar.Wiki.Page.Open;
        AutomationProperties.SetName(OpenButton, Ar.Wiki.Page.Open);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        HintText.Text = Ar.Wiki.Page.Hint;

        // The two limits are stated before anything is read, so a reader who came to edit a page learns it
        // here instead of after loading one.
        LimitsPane.SetReadableText(WikiText.EditingNotAvailable + Environment.NewLine + WikiText.NoPageList);

        RepositoryLineText.Text = repository is null ? string.Empty : WikiText.RepositoryLine(repository.FullName);
        PageNameBox.Text = WikiParameter.DefaultPage;

        OpenButton.Click += (_, _) => _ = ReadTypedPageAsync();
        RefreshButton.Click += (_, _) => _ = ReadTypedPageAsync();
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

        return ReadPageAsync(WikiParameter.DefaultPage, ct);
    }

    /// <summary>
    /// Reads the page named in the field. An empty name is refused here, with the field focused, instead of
    /// asking GitHub for a page with no name.
    /// </summary>
    private Task ReadTypedPageAsync()
    {
        if (_repository is null || _context.IsDemoSession)
        {
            return Task.CompletedTask;
        }

        var name = PageNameBox.Text.Trim();

        if (name.Length == 0)
        {
            ShowStatus(Ar.Wiki.Page.Error.EmptyName);
            AnnounceAssertive(Ar.Wiki.Page.Error.EmptyName);
            PageNameBox.Focus();
            return Task.CompletedTask;
        }

        return ReadPageAsync(name, CancellationToken.None);
    }

    private async Task ReadPageAsync(string pageName, CancellationToken ct)
    {
        if (_busy || _repository is null)
        {
            return;
        }

        _busy = true;
        SetControlsEnabled(false);
        ShowStatus(Ar.Wiki.Page.Loading);
        BodyPane.SetReadableText(string.Empty);
        AddressPane.SetReadableText(string.Empty);

        try
        {
            var page = await _context.Runner
                .RunAsync(
                    WikiOperations.Page,
                    token => _context.Wiki.GetPageAsync(_repository.Owner, _repository.Name, pageName, token),
                    ct)
                .ConfigureAwait(true);

            PageNameBox.Text = page.PageName;

            if (page.TooLarge)
            {
                // Nothing of a page this size is shown: the sentence carries the size and the address, so a
                // reader is never handed a part of a page as if it were the page.
                BodyPane.SetReadableText(WikiText.TooLarge(page.CharacterCount, page.WebUrl));
                AddressPane.SetReadableText(WikiText.AddressLine(page.WebUrl));
                ShowStatus(WikiText.TooLarge(page.CharacterCount, page.WebUrl));
                Announce(WikiText.Loaded(page.PageName));
                return;
            }

            BodyPane.SetReadableText(string.IsNullOrWhiteSpace(page.Markdown) ? Ar.Wiki.Page.Body.Empty : page.Markdown);
            AddressPane.SetReadableText(WikiText.AddressLine(page.WebUrl));

            var sentence = WikiText.Loaded(page.PageName);
            ShowStatus(sentence);
            Announce(sentence);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            // GitHub answers 404 both for a page that is not there and for a repository whose wiki is off,
            // so the sentence names both cases instead of guessing which one it was.
            BodyPane.SetReadableText(Ar.Wiki.Page.Error.NotFound);
            ShowStatus(Ar.Wiki.Page.Error.NotFound);
            AnnounceAssertive(Ar.Wiki.Page.Error.NotFound);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            BodyPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            Announce(Ar.Error.NotImplemented.Body);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            BodyPane.SetReadableText(message);
            ShowStatus(message);
            AnnounceAssertive(message);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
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

    private void SetControlsEnabled(bool enabled)
    {
        var usable = enabled && !_busy && _repository is not null && !_context.IsDemoSession;

        PageNameBox.IsEnabled = usable;
        OpenButton.IsEnabled = usable;
        RefreshButton.IsEnabled = usable;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && PageNameBox.IsKeyboardFocusWithin)
        {
            // Enter in the page field reads the page it names; it never sends anything.
            e.Handled = true;
            _ = ReadTypedPageAsync();
            return;
        }

        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = ReadTypedPageAsync();
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));
}
