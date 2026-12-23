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
/// Who collaborates on one repository, and with how much access.
///
/// The permission is one choice beside the list, and the three buttons use it: adding a collaborator sends
/// the chosen permission, changing one sends the chosen permission for the selected row, and removing one
/// needs no permission at all. That is why the choice sits between the list and the buttons rather than
/// inside a dialog per action: a reader sets it once and then acts.
///
/// Every change is a separate confirmed write, and the list is re-read after each one, so what is on
/// screen is what GitHub holds rather than what the app hoped.
/// </summary>
public partial class CollaboratorsView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly RepositorySettingsParameter _repository;
    private bool _busy;

    /// <summary>Creates the screen for one repository.</summary>
    public CollaboratorsView(ScreenContext context, RepositorySettingsParameter repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        HeadingText.Text = Ar.Repo.Write.Collab.Title;
        RepositoryLineText.Text = Strings.Format(Ar.Release.List.Repository, Bidi.Isolate(repository.FullName));

        PermissionLabel.Text = Ar.Repo.Write.Collab.PermissionLabel;
        AutomationProperties.SetName(PermissionCombo, Ar.Repo.Write.Collab.PermissionLabel);

        AutomationProperties.SetName(CollaboratorList, Ar.Repo.Write.Collab.Title);
        AutomationProperties.SetHelpText(CollaboratorList, Ar.Repo.Write.Collab.Hint);

        AddButton.Content = Ar.Repo.Write.Collab.AddButton;
        AutomationProperties.SetName(AddButton, Ar.Repo.Write.Collab.AddButton);

        ChangeButton.Content = Ar.Repo.Write.Collab.ChangeButton;
        AutomationProperties.SetName(ChangeButton, Ar.Repo.Write.Collab.ChangeButton);
        ChangeButton.IsEnabled = false;

        RemoveButton.Content = Ar.Repo.Write.Collab.RemoveButton;
        AutomationProperties.SetName(RemoveButton, Ar.Repo.Write.Collab.RemoveButton);
        RemoveButton.IsEnabled = false;

        HintText.Text = Ar.Repo.Write.Collab.Hint;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        // Weakest first, which is the order a person reads a list of permissions in: the choice that gives
        // the least away comes before the one that gives everything.
        foreach (var choice in RepositoryWriteText.PermissionChoices)
        {
            PermissionCombo.Items.Add(choice);
        }

        PermissionCombo.SelectedIndex = 0;

        CollaboratorList.SelectionChanged += OnSelectionChanged;
        AddButton.Click += (_, _) => _ = AddAsync();
        ChangeButton.Click += (_, _) => _ = ChangeAsync();
        RemoveButton.Click += (_, _) => _ = RemoveAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.RepositoryCollaborators;

    /// <inheritdoc />
    public string AccessibleName => Ar.Repo.Write.Collab.Screen;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>No shortcut changes anyone's access: each action is its own button and its own question.</summary>
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadCollaboratorsAsync(ct);
    }

    private async Task LoadCollaboratorsAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Repo.Write.Collab.Loading);

        try
        {
            var collaborators = await _context.Runner
                .RunAsync(
                    RepositoryOperations.Collaborators,
                    token => _context.RepositoryWrites.GetCollaboratorsAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            CollaboratorList.Items.Clear();

            foreach (var collaborator in collaborators)
            {
                CollaboratorList.Items.Add(new CollaboratorRow(collaborator));
            }

            if (collaborators.Count == 0)
            {
                ShowStatus(Ar.Repo.Write.Collab.Empty);
                Announce(Ar.Repo.Write.Collab.Empty, assertive: false);
                return;
            }

            var loaded = RepositoryWriteText.CollaboratorCount(collaborators.Count);
            ShowStatus(loaded);
            Announce(loaded, assertive: false);

            CollaboratorList.SelectedIndex = 0;
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = CollaboratorList.SelectedItem as CollaboratorRow;

        ChangeButton.IsEnabled = row is not null && !_busy;
        RemoveButton.IsEnabled = row is not null && !_busy;

        if (row is null)
        {
            return;
        }

        // The choice moves to what the selected account holds now, so changing it is one arrow away from
        // the truth rather than from the weakest permission in the list.
        for (var index = 0; index < PermissionCombo.Items.Count; index++)
        {
            if (PermissionCombo.Items[index] is PermissionChoice choice
                && string.Equals(choice.Value, row.Collaborator.Permission, StringComparison.Ordinal))
            {
                PermissionCombo.SelectedIndex = index;
                break;
            }
        }

        ShowStatus(row.ToString());
    }

    private async Task AddAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var login = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Collab.AddTitle,
            Ar.Repo.Write.Collab.AddPrompt);

        if (login is null)
        {
            return;
        }

        var account = login.Trim();

        if (account.Length == 0)
        {
            ShowStatus(Ar.Repo.Write.Collab.NoLogin);
            Announce(Ar.Repo.Write.Collab.NoLogin, assertive: true);
            return;
        }

        var permission = (PermissionCombo.SelectedItem as PermissionChoice)?.Value ?? RepositoryPermissions.Push;

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Collab.AddTitle,
            RepositoryWriteText.ConfirmCollaborator(account, permission),
            Ar.Repo.Write.Collab.AddButton);

        if (!confirmed)
        {
            AddButton.Focus();
            return;
        }

        await RunWriteAsync(
            token => _context.RepositoryWrites.SetCollaboratorAsync(_repository.Owner, _repository.Name, account, permission, token),
            RepositoryWriteText.CollaboratorSaved(account, permission),
            AddButton).ConfigureAwait(true);
    }

    private async Task ChangeAsync()
    {
        if (_busy || _context.IsDemoSession || CollaboratorList.SelectedItem is not CollaboratorRow row)
        {
            if (CollaboratorList.SelectedItem is null)
            {
                ShowStatus(Ar.Repo.Write.Collab.NoSelection);
                Announce(Ar.Repo.Write.Collab.NoSelection, assertive: true);
            }

            return;
        }

        var permission = (PermissionCombo.SelectedItem as PermissionChoice)?.Value ?? RepositoryPermissions.Push;

        if (string.Equals(permission, row.Collaborator.Permission, StringComparison.Ordinal))
        {
            ShowStatus(Ar.Repo.Write.Settings.NoChanges);
            Announce(Ar.Repo.Write.Settings.NoChanges, assertive: false);
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Collab.ChangeButton,
            RepositoryWriteText.ConfirmCollaborator(row.Collaborator.Login, permission),
            Ar.Repo.Write.Collab.ChangeButton);

        if (!confirmed)
        {
            ChangeButton.Focus();
            return;
        }

        await RunWriteAsync(
            token => _context.RepositoryWrites.SetCollaboratorAsync(_repository.Owner, _repository.Name, row.Collaborator.Login, permission, token),
            RepositoryWriteText.CollaboratorChanged(row.Collaborator.Login, permission),
            ChangeButton).ConfigureAwait(true);
    }

    private async Task RemoveAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        if (CollaboratorList.SelectedItem is not CollaboratorRow row)
        {
            ShowStatus(Ar.Repo.Write.Collab.NoSelection);
            Announce(Ar.Repo.Write.Collab.NoSelection, assertive: true);
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Collab.RemoveTitle,
            RepositoryWriteText.ConfirmRemoveCollaborator(row.Collaborator.Login, _repository.FullName),
            Ar.Repo.Write.Collab.RemoveButton);

        if (!confirmed)
        {
            RemoveButton.Focus();
            return;
        }

        await RunWriteAsync(
            token => _context.RepositoryWrites.RemoveCollaboratorAsync(_repository.Owner, _repository.Name, row.Collaborator.Login, token),
            RepositoryWriteText.CollaboratorRemoved(row.Collaborator.Login),
            RemoveButton).ConfigureAwait(true);
    }

    /// <summary>
    /// Runs one collaborator write, announces what happened, and re-reads the list. The re-read is the
    /// point: a permission change answers 204 with no body, so the only proof it took is the list.
    /// </summary>
    private async Task RunWriteAsync(Func<CancellationToken, Task> write, string doneSentence, Button focusAfter)
    {
        _busy = true;
        SetActionsEnabled(false);
        ShowStatus(Ar.Repo.Write.Sending);

        try
        {
            await _context.Runner
                .RunAsync(
                    RepositoryOperations.Collaborators,
                    async token =>
                    {
                        await write(token).ConfigureAwait(false);
                        return true;
                    },
                    CancellationToken.None)
                .ConfigureAwait(true);

            Announce(doneSentence, assertive: true);
            ShowStatus(doneSentence);

            await LoadCollaboratorsAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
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
            _busy = false;
            SetActionsEnabled(true);
            focusAfter.Focus();
        }
    }

    private void SetActionsEnabled(bool enabled)
    {
        CollaboratorList.IsEnabled = enabled;
        PermissionCombo.IsEnabled = enabled;
        AddButton.IsEnabled = enabled;
        ChangeButton.IsEnabled = enabled && CollaboratorList.SelectedItem is CollaboratorRow;
        RemoveButton.IsEnabled = enabled && CollaboratorList.SelectedItem is CollaboratorRow;
    }

    private void ShowDemoState()
    {
        SetActionsEnabled(false);
        HintText.Text = Ar.Repo.Write.Collab.Demo;
        ShowStatus(Ar.Repo.Write.Collab.Demo);
        Announce(Ar.Repo.Write.Collab.Demo, assertive: false);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));

    /// <summary>One collaborator row: the sentence a reader hears, and the account it stands for.</summary>
    private sealed class CollaboratorRow
    {
        private readonly string _text;

        public CollaboratorRow(CollaboratorInfo collaborator)
        {
            Collaborator = collaborator;
            _text = RepositoryWriteText.DescribeCollaborator(collaborator);
        }

        public CollaboratorInfo Collaborator { get; }

        public override string ToString() => _text;
    }
}
