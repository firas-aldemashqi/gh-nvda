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
using GhNvda.Services.Repositories;

namespace GhNvda.App.Screens.Repositories;

/// <summary>
/// The form that creates one repository in the signed-in account: a name, a description and whether it
/// starts private.
///
/// Why so few fields: GitHub's create endpoint takes twenty, and every one of them has a default that
/// matches what a person expects. A form that asked for all of them would be a form nobody finishes, and
/// the rest is one PATCH away on the settings screen this form leads to. The name rule is stated here in
/// Arabic before the button, because GitHub's own refusal arrives after the confirmation question.
/// </summary>
public partial class RepositoryComposeView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private bool _busy;

    /// <summary>Creates the form.</summary>
    public RepositoryComposeView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        HeadingText.Text = Ar.Repo.Write.New.Title;

        NameLabel.Text = Ar.Repo.Write.NewNameLabel;
        AutomationProperties.SetName(NameBox, Ar.Repo.Write.NewNameLabel);
        AutomationProperties.SetHelpText(NameBox, Ar.Repo.Write.NewNameHint);

        DescriptionLabel.Text = Ar.Repo.Detail.Description;
        AutomationProperties.SetName(DescriptionBox, Ar.Repo.Detail.Description);
        AutomationProperties.SetHelpText(DescriptionBox, Ar.Repo.Write.NewDescriptionHint);

        PrivateCheck.Content = Ar.Repo.Write.New.Private;
        AutomationProperties.SetName(PrivateCheck, Ar.Repo.Write.New.Private);

        CreateButton.Content = Ar.Repo.Write.New.Create;
        AutomationProperties.SetName(CreateButton, Ar.Repo.Write.New.Create);

        HintText.Text = Ar.Repo.Write.Form.Hint;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        CreateButton.Click += (_, _) => _ = CreateAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.RepositoryCompose;

    /// <inheritdoc />
    public string AccessibleName => Ar.Repo.Write.New.Screen;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>No shortcut creates a repository: the button below the fields is the only way.</summary>
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
        }

        return Task.CompletedTask;
    }

    private async Task CreateAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var name = NameBox.Text.Trim();

        if (name.Length == 0)
        {
            ShowStatus(Ar.Repo.Write.New.NoName);
            Announce(Ar.Repo.Write.New.NoName, assertive: true);
            NameBox.Focus();
            return;
        }

        if (!RepositoryWriteText.IsUsableName(name))
        {
            ShowStatus(Ar.Repo.Write.NewNameInvalid);
            Announce(Ar.Repo.Write.NewNameInvalid, assertive: true);
            NameBox.Focus();
            return;
        }

        var draft = new NewRepositoryDraft(name, DescriptionBox.Text, PrivateCheck.IsChecked == true);

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.NewConfirmTitle,
            RepositoryWriteText.ConfirmCreate(draft),
            Ar.Repo.Write.New.Create);

        if (!confirmed)
        {
            CreateButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Repo.Write.Sending);

        try
        {
            var created = await _context.Runner
                .RunAsync(
                    RepositoryOperations.Create,
                    token => _context.RepositoryWrites.CreateAsync(draft, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            Announce(RepositoryWriteText.Created(created), assertive: true);

            // The list is opened again so the new repository is where a person looks for it, rather than
            // left on a form that no longer describes anything.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.RepositoriesList,
                ShellRegionId.List,
                Ar.Repo.List.Title)).ConfigureAwait(true);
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
            SetFormEnabled(true);
        }
    }

    private void ShowFailure(GitHubException failure)
    {
        var message = ErrorText.Body(failure.Error);
        ShowStatus(message);
        Announce(message, assertive: true);
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        CreateButton.Focus();
    }

    private void SetFormEnabled(bool enabled)
    {
        NameBox.IsEnabled = enabled;
        DescriptionBox.IsEnabled = enabled;
        PrivateCheck.IsEnabled = enabled;
        CreateButton.IsEnabled = enabled;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        HintText.Text = Ar.Repo.Write.New.Demo;
        ShowStatus(Ar.Repo.Write.New.Demo);
        Announce(Ar.Repo.Write.New.Demo, assertive: false);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));
}
