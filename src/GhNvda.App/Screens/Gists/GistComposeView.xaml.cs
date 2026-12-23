using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Gists;

namespace GhNvda.App.Screens.Gists;

/// <summary>
/// The new-gist form: a description, one file's name and text, and whether the gist is public.
///
/// The public switch starts off. GitHub's own default for a new gist is secret, and publishing is the choice
/// that cannot be taken back quietly, so the form starts where the reader is safe and says in the hint what
/// each choice means.
///
/// Nothing is sent until the create button is chosen and the confirmation question is answered. A failed
/// creation leaves every field as it was typed and says in Arabic what did not happen.
/// </summary>
public partial class GistComposeView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private bool _busy;

    /// <summary>Creates the form. It needs no parameter: a new gist belongs to the signed-in account.</summary>
    public GistComposeView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        HeadingText.Text = Ar.Gist.Compose.Title;
        ScopeText.Text = Ar.Gist.List.Scope;

        DescriptionLabel.Text = Ar.Gist.Compose.Description;
        AutomationProperties.SetName(DescriptionBox, Ar.Gist.Compose.Description);
        AutomationProperties.SetHelpText(DescriptionBox, Ar.Gist.Compose.Hint.Description);

        FileNameLabel.Text = Ar.Gist.Compose.FileName;
        AutomationProperties.SetName(FileNameBox, Ar.Gist.Compose.FileName);
        AutomationProperties.SetHelpText(FileNameBox, Ar.Gist.Compose.Hint.FileName);

        ContentLabel.Text = Ar.Gist.Compose.Content;
        AutomationProperties.SetName(ContentBox, Ar.Gist.Compose.Content);
        AutomationProperties.SetHelpText(ContentBox, Ar.Gist.Compose.Hint.Content);

        PublicCheck.Content = Ar.Gist.Compose.Public;
        AutomationProperties.SetName(PublicCheck, Ar.Gist.Compose.Public);
        AutomationProperties.SetHelpText(PublicCheck, Ar.Gist.Compose.Hint.Public);
        PublicCheck.IsChecked = false;

        CreateButton.Content = Ar.Gist.Compose.Create;
        AutomationProperties.SetName(CreateButton, Ar.Gist.Compose.Create);

        HintText.Text = Ar.Gist.Compose.Hint.Form;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        CreateButton.Click += (_, _) => _ = CreateAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.GistCompose;

    /// <inheritdoc />
    public string AccessibleName => Ar.Gist.Compose.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>
    /// No screen-level shortcut writes anything. The only way a gist is created is the button below the
    /// fields, so there is no key that can publish a draft by accident.
    /// </summary>
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        ShowStatus(Ar.Gist.Compose.Ready);
        Announce(Ar.Gist.Compose.Ready);
        return Task.CompletedTask;
    }

    private async Task CreateAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var draft = ReadDraft();

        if (draft.IsMissingFileName)
        {
            // Nothing is sent: the app says what is missing and puts focus where the reader can fix it.
            ShowStatus(Ar.Gist.Write.NoFileName);
            AnnounceAssertive(Ar.Gist.Write.NoFileName);
            FileNameBox.Focus();
            return;
        }

        if (draft.IsMissingContent)
        {
            ShowStatus(Ar.Gist.Write.NoContent);
            AnnounceAssertive(Ar.Gist.Write.NoContent);
            ContentBox.Focus();
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Gist.Write.ConfirmCreate,
            GistText.ConfirmCreate(draft),
            Ar.Gist.Compose.Create);

        if (!confirmed)
        {
            CreateButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Gist.Write.Sending);

        try
        {
            var created = await _context.Runner
                .RunAsync(
                    GistOperations.Create,
                    token => _context.Gists.CreateGistAsync(draft, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            // The one sentence the user hears after a creation: what exists, by its id.
            var sentence = GistText.Created(created.Id);
            AnnounceAssertive(sentence);

            // The created gist is opened, so the reader can hear what actually landed on GitHub.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.GistDetail,
                ShellRegionId.Detail,
                Ar.Gist.View.Title,
                new GistDetailParameter(created.Id)));
        }
        catch (GitHubException failure)
        {
            var message = GistText.CreateFailed(failure.Error);
            ShowStatus(message);
            AnnounceAssertive(message);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            CreateButton.Focus();
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _busy = false;
            SetFormEnabled(true);
        }
    }

    private GistDraft ReadDraft() => new(
        DescriptionBox.Text,
        PublicCheck.IsChecked == true,
        FileNameBox.Text,
        ContentBox.Text);

    private void SetFormEnabled(bool enabled)
    {
        DescriptionBox.IsEnabled = enabled;
        FileNameBox.IsEnabled = enabled;
        ContentBox.IsEnabled = enabled;
        PublicCheck.IsEnabled = enabled;
        CreateButton.IsEnabled = enabled;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        HintText.Text = Ar.Gist.Compose.Demo;
        ShowStatus(Ar.Gist.Compose.Demo);
        Announce(Ar.Gist.Compose.Demo);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));
}
