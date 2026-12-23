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
using GhNvda.Services.PullRequests;

namespace GhNvda.App.Screens.PullRequests;

/// <summary>
/// The new-pull-request form of one repository: the head branch, the base branch, a title, a description
/// and the draft switch.
///
/// Why it is a screen of its own instead of a field on the list: opening a pull request notifies people, so
/// it is a deliberate step. Nothing on this screen writes until the create button is chosen and the
/// confirmation question is answered, and that question names both branches, the title and whether the
/// request will ask anybody for a review. Enter inside a field adds a line; Tab moves on.
///
/// The draft switch starts on, because a draft asks nobody for a review and a request that notifies a
/// reviewer by accident cannot be taken back from their inbox. The hint says so, and the confirmation
/// repeats the state before anything is sent.
///
/// The branches are read from GitHub before the form is used. When that read fails the form cannot open a
/// pull request, because a pull request needs two branches, so it says so and leaves the button disabled
/// instead of sending a request that would fail.
/// </summary>
public partial class PullRequestComposeView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly PullRequestComposeParameter _repository;
    private PullRequestBranchList _branches = PullRequestBranchList.Empty;
    private bool _busy;

    /// <summary>Creates the form for one repository.</summary>
    public PullRequestComposeView(ScreenContext context, PullRequestComposeParameter repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        HeadingText.Text = PullRequestText.ComposeHeading(repository.FullName);
        RepositoryLineText.Text = PullRequestText.RepositoryLine(repository.FullName);

        HeadLabel.Text = Ar.Pr.Compose.Head;
        AutomationProperties.SetName(HeadCombo, Ar.Pr.Compose.Head);
        AutomationProperties.SetHelpText(HeadCombo, Ar.Pr.Compose.Hint.Head);

        BaseLabel.Text = Ar.Pr.Compose.Base;
        AutomationProperties.SetName(BaseCombo, Ar.Pr.Compose.Base);
        AutomationProperties.SetHelpText(BaseCombo, Ar.Pr.Compose.Hint.Base);

        TitleLabel.Text = Ar.Pr.Compose.TitleField;
        AutomationProperties.SetName(TitleBox, Ar.Pr.Compose.TitleField);
        AutomationProperties.SetHelpText(TitleBox, Ar.Pr.Compose.Hint.Title);

        BodyLabel.Text = Ar.Pr.Compose.Body;
        AutomationProperties.SetName(BodyBox, Ar.Pr.Compose.Body);
        AutomationProperties.SetHelpText(BodyBox, Ar.Pr.Compose.Hint.Body);

        DraftCheck.Content = Ar.Pr.Compose.Draft;
        AutomationProperties.SetName(DraftCheck, Ar.Pr.Compose.Draft);
        AutomationProperties.SetHelpText(DraftCheck, Ar.Pr.Compose.Hint.Draft);

        // The safe default: a draft asks nobody for a review, and a request that reached a reviewer by
        // accident cannot be recalled.
        DraftCheck.IsChecked = true;

        CreateButton.Content = Ar.Pr.Compose.Create;
        AutomationProperties.SetName(CreateButton, Ar.Pr.Compose.Create);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        HintText.Text = Ar.Pr.Compose.Hint.Form;

        CreateButton.Click += (_, _) => _ = CreateAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.PullRequestCompose;

    /// <inheritdoc />
    public string AccessibleName => Ar.Pr.Compose.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>
    /// No screen-level shortcut writes anything. The only way a pull request is opened is the button below
    /// the fields, so no key can send a draft by accident.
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

        return LoadBranchesAsync(ct);
    }

    private async Task LoadBranchesAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Pr.Compose.Loading);
        SetFormEnabled(false);

        try
        {
            var branches = await _context.Runner
                .RunAsync(
                    PullRequestOperations.Branches,
                    token => _context.PullRequests.GetBranchesAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            _branches = branches;
            FillBranches(branches);

            if (branches.IsEmpty)
            {
                ShowStatus(Ar.Pr.Compose.NoBranches);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.NoBranches, AnnouncementPriority.Polite));
                return;
            }

            SetFormEnabled(true);
            ShowStatus(Ar.Pr.Compose.Ready);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.Ready, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            // Without two branches there is nothing to open, so the form says what is missing and keeps
            // the button disabled rather than sending a request GitHub would refuse.
            var message = Ar.Pr.Compose.BranchesFailed + Environment.NewLine + ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void FillBranches(PullRequestBranchList branches)
    {
        HeadCombo.Items.Clear();
        BaseCombo.Items.Clear();

        foreach (var branch in branches.Branches)
        {
            var text = PullRequestText.BranchRow(branch);
            HeadCombo.Items.Add(new BranchChoice(branch, text));
            BaseCombo.Items.Add(new BranchChoice(branch, text));
        }

        // The caller may already know one or both branches; when it does, that branch is the selection
        // and the form does not make the reader find it again.
        var head = string.IsNullOrWhiteSpace(_repository.Head) ? branches.HeadSelection : _repository.Head!;
        var baseBranch = string.IsNullOrWhiteSpace(_repository.Base) ? branches.BaseSelection : _repository.Base!;

        HeadCombo.SelectedIndex = IndexOf(HeadCombo, head);
        BaseCombo.SelectedIndex = IndexOf(BaseCombo, baseBranch);
    }

    private static int IndexOf(ComboBox combo, string branchName)
    {
        for (var index = 0; index < combo.Items.Count; index++)
        {
            if (combo.Items[index] is BranchChoice choice
                && string.Equals(choice.Branch.Name, branchName, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return combo.Items.Count > 0 ? 0 : -1;
    }

    private async Task CreateAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        if (HeadCombo.SelectedItem is not BranchChoice head || BaseCombo.SelectedItem is not BranchChoice baseChoice)
        {
            ShowStatus(Ar.Pr.Compose.NoBranches);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.NoBranches, AnnouncementPriority.Assertive));
            return;
        }

        var title = (TitleBox.Text ?? string.Empty).Trim();

        if (title.Length == 0)
        {
            // Nothing is sent: the app says what is missing and puts focus where the reader can fix it.
            ShowStatus(Ar.Pr.Compose.NoTitle);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.NoTitle, AnnouncementPriority.Assertive));
            TitleBox.Focus();
            return;
        }

        if (string.Equals(head.Branch.Name, baseChoice.Branch.Name, StringComparison.Ordinal))
        {
            ShowStatus(Ar.Pr.Compose.SameBranch);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.SameBranch, AnnouncementPriority.Assertive));
            BaseCombo.Focus();
            return;
        }

        var draft = DraftCheck.IsChecked == true;
        var body = BodyBox.Text ?? string.Empty;

        var question = PullRequestText.ComposeQuestion(
            _repository.FullName,
            head.Branch.Name,
            baseChoice.Branch.Name,
            title,
            draft);

        if (!ConfirmDialog.Ask(Window.GetWindow(this), Ar.Pr.Compose.Confirm.Title, question, Ar.Pr.Compose.Create))
        {
            CreateButton.Focus();
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Pr.Compose.Sending);

        try
        {
            var created = await _context.Runner
                .RunAsync(
                    PullRequestOperations.Create,
                    token => _context.PullRequests.CreatePullRequestAsync(
                        _repository.Owner,
                        _repository.Name,
                        head.Branch.Name,
                        baseChoice.Branch.Name,
                        title,
                        body,
                        draft,
                        token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            if (created is null)
            {
                // No pull request came back, so none was opened: the sentence says that and nothing else.
                var missing = PullRequestText.ComposeFailed(GitHubError.Create(
                    GitHubErrorKind.Validation,
                    PullRequestOperations.Create,
                    "GitHub did not return the pull request it was asked to open."));

                ShowStatus(missing);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(missing, AnnouncementPriority.Assertive));
                return;
            }

            var sentence = PullRequestText.Created(created.Number, _repository.FullName);
            ShowStatus(sentence);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Assertive));

            if (created.Draft)
            {
                // What GitHub actually did, not what was asked for: a request that stayed a draft must not
                // leave a reader believing a reviewer was asked.
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.CreatedDraft, AnnouncementPriority.Polite));
            }

            // The created pull request is opened, so the reader can hear what actually landed on GitHub.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.PullRequestDetail,
                ShellRegionId.Detail,
                Ar.Pr.Detail.Title,
                new PullRequestDetailParameter(_repository.Owner, _repository.Name, created.Number)));
        }
        catch (GitHubException failure)
        {
            var message = PullRequestText.ComposeFailed(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            CreateButton.Focus();
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SetFormEnabled(!busy);
    }

    private void SetFormEnabled(bool enabled)
    {
        HeadCombo.IsEnabled = enabled && !_branches.IsEmpty;
        BaseCombo.IsEnabled = enabled && !_branches.IsEmpty;
        TitleBox.IsEnabled = enabled;
        BodyBox.IsEnabled = enabled;
        DraftCheck.IsEnabled = enabled;
        CreateButton.IsEnabled = enabled && !_branches.IsEmpty;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        DraftCheck.IsChecked = true;
        HintText.Text = Ar.Pr.Compose.Demo;
        ShowStatus(Ar.Pr.Compose.Demo);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Compose.Demo, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One branch in a combo box: the row a reader hears, and the branch behind it.</summary>
    private sealed class BranchChoice
    {
        public BranchChoice(PullRequestBranch branch, string text)
        {
            Branch = branch;
            Text = text;
        }

        public PullRequestBranch Branch { get; }

        public string Text { get; }

        public override string ToString() => Text;
    }
}
