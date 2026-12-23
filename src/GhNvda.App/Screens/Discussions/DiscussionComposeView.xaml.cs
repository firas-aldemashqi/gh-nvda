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
using GhNvda.Services.Discussions;

namespace GhNvda.App.Screens.Discussions;

/// <summary>
/// The new-discussion form of one repository: a category, a title and a body.
///
/// The category is not a suggestion: every discussion on GitHub belongs to one, so the form reads the
/// repository's categories first and refuses to send until one is chosen. When that read fails, the form
/// says so and stays disabled, because a discussion created without a category does not exist on GitHub.
///
/// Nothing is sent until the create button is chosen and the confirmation question is answered. A failed
/// creation leaves every field as it was typed and says in Arabic what did not happen.
/// </summary>
public partial class DiscussionComposeView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly DiscussionComposeParameter _repository;
    private bool _busy;

    /// <summary>Creates the form for one repository.</summary>
    public DiscussionComposeView(ScreenContext context, DiscussionComposeParameter repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        HeadingText.Text = Ar.Discussion.Compose.Title;
        RepositoryLineText.Text = DiscussionText.RepositoryLine(repository.FullName);

        CategoryLabel.Text = Ar.Discussion.Compose.Category;
        AutomationProperties.SetName(CategoryCombo, Ar.Discussion.Compose.Category);
        AutomationProperties.SetHelpText(CategoryCombo, Ar.Discussion.Compose.CategoryHint);

        TitleLabel.Text = Ar.Discussion.Compose.TitleField;
        AutomationProperties.SetName(TitleBox, Ar.Discussion.Compose.TitleField);
        AutomationProperties.SetHelpText(TitleBox, Ar.Discussion.Compose.Hint.Title);

        BodyLabel.Text = Ar.Discussion.Compose.Body;
        AutomationProperties.SetName(BodyBox, Ar.Discussion.Compose.Body);
        AutomationProperties.SetHelpText(BodyBox, Ar.Discussion.Compose.Hint.Body);

        CreateButton.Content = Ar.Discussion.Compose.Create;
        AutomationProperties.SetName(CreateButton, Ar.Discussion.Compose.Create);

        HintText.Text = Ar.Discussion.Compose.Hint.Form;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        CreateButton.Click += (_, _) => _ = CreateAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.DiscussionCompose;

    /// <inheritdoc />
    public string AccessibleName => Ar.Discussion.Compose.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>
    /// No screen-level shortcut writes anything. The only way a discussion is created is the button below the
    /// fields, so there is no key that can send a draft by accident.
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

        return LoadCategoriesAsync(ct);
    }

    private async Task LoadCategoriesAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Discussion.Compose.Loading);

        try
        {
            var categories = await _context.Runner
                .RunAsync(
                    DiscussionOperations.Compose,
                    token => _context.Discussions.GetCategoriesAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            CategoryCombo.Items.Clear();

            foreach (var category in categories)
            {
                CategoryCombo.Items.Add(new CategoryChoice(category.Id, category.Name));
            }

            if (categories.Count == 0)
            {
                // A repository with discussions turned off has no category to choose, and GitHub will not
                // create a discussion without one. The form says that instead of failing after a question.
                CategoryCombo.IsEnabled = false;
                SetFormEnabled(false);
                ShowStatus(Ar.Discussion.Compose.NoCategories);
                Announce(Ar.Discussion.Compose.NoCategories);
                return;
            }

            CategoryCombo.SelectedIndex = 0;
            ShowStatus(Ar.Discussion.Compose.Ready);
            Announce(Ar.Discussion.Compose.Ready);
        }
        catch (GitHubException failure)
        {
            // A discussion needs a category, so a form that could not read them cannot create one. It says
            // why and stays disabled, instead of offering a button that would fail.
            CategoryCombo.Items.Clear();
            CategoryCombo.IsEnabled = false;
            SetFormEnabled(false);
            ShowStatus(Ar.Discussion.Compose.OptionsFailed);
            Announce(Ar.Discussion.Compose.OptionsFailed);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private async Task CreateAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var draft = ReadDraft();

        if (draft.IsMissingCategory)
        {
            ShowStatus(Ar.Discussion.Write.NoCategory);
            AnnounceAssertive(Ar.Discussion.Write.NoCategory);
            CategoryCombo.Focus();
            return;
        }

        if (draft.IsMissingTitle)
        {
            // Nothing is sent: the app says what is missing and puts focus where the reader can fix it.
            ShowStatus(Ar.Discussion.Write.NoTitle);
            AnnounceAssertive(Ar.Discussion.Write.NoTitle);
            TitleBox.Focus();
            return;
        }

        if (draft.IsMissingBody)
        {
            ShowStatus(Ar.Discussion.Write.NoBody);
            AnnounceAssertive(Ar.Discussion.Write.NoBody);
            BodyBox.Focus();
            return;
        }

        var categoryName = (CategoryCombo.SelectedItem as CategoryChoice)?.Label ?? string.Empty;

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Discussion.Write.ConfirmCreate,
            DiscussionText.ConfirmCreate(draft, _repository.FullName, categoryName),
            Ar.Discussion.Compose.Create);

        if (!confirmed)
        {
            CreateButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Discussion.Write.Sending);

        try
        {
            var created = await _context.Runner
                .RunAsync(
                    DiscussionOperations.Create,
                    token => _context.Discussions.CreateDiscussionAsync(_repository.Owner, _repository.Name, draft, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            // The one sentence the user hears after a creation: what exists and where, with its number.
            var sentence = DiscussionText.Created(created.Number, _repository.FullName);
            AnnounceAssertive(sentence);

            // The created discussion is opened, so the reader can hear what actually landed on GitHub.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.DiscussionDetail,
                ShellRegionId.Detail,
                Ar.Discussion.View.Title,
                new DiscussionDetailParameter(_repository.Owner, _repository.Name, created.Number)));
        }
        catch (GitHubException failure)
        {
            var message = DiscussionText.CreateFailed(failure.Error);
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

    private NewDiscussionDraft ReadDraft()
    {
        var categoryId = (CategoryCombo.SelectedItem as CategoryChoice)?.Id ?? string.Empty;

        return new NewDiscussionDraft(categoryId, TitleBox.Text, BodyBox.Text);
    }

    private void SetFormEnabled(bool enabled)
    {
        CategoryCombo.IsEnabled = enabled && CategoryCombo.Items.Count > 0;
        TitleBox.IsEnabled = enabled;
        BodyBox.IsEnabled = enabled;
        CreateButton.IsEnabled = enabled;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        CategoryCombo.Items.Clear();
        HintText.Text = Ar.Discussion.Compose.Demo;
        ShowStatus(Ar.Discussion.Compose.Demo);
        Announce(Ar.Discussion.Compose.Demo);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>One category choice: GitHub's node id and the name the repository gave it.</summary>
    private sealed record CategoryChoice(string Id, string Label)
    {
        public override string ToString() => Label;
    }
}
