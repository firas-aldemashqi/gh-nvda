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
using GhNvda.Services.Issues;

namespace GhNvda.App.Screens.Issues;

/// <summary>
/// The new-issue form of one repository: a title, a description, the labels the repository defines, and
/// one assignee.
///
/// Why it is a screen of its own instead of a field on the list: opening a form is a deliberate step, and
/// nothing on this screen writes until the create button is chosen and the confirmation question is
/// answered. Enter inside a field adds a line; Tab moves on. A failed creation leaves every field as it
/// was typed, says in Arabic what did not happen (or that the outcome is unconfirmed, when GitHub never
/// answered), and shows the classified reason.
///
/// The labels and the assignees are read from GitHub before the form is used. When that read fails the
/// form still works without them, and says so, instead of blocking a title and a description that need
/// nothing from that request.
/// </summary>
public partial class IssueComposeView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly IssueComposeParameter _repository;
    private readonly List<IssueAttachment> _attachments = new();
    private bool _busy;

    /// <summary>Creates the form for one repository.</summary>
    public IssueComposeView(ScreenContext context, IssueComposeParameter repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        HeadingText.Text = Ar.Issue.Compose.Title;
        RepositoryLineText.Text = IssueText.RepositoryLine(repository.FullName);

        TitleLabel.Text = Ar.Issue.Compose.TitleField;
        AutomationProperties.SetName(TitleBox, Ar.Issue.Compose.TitleField);
        AutomationProperties.SetHelpText(TitleBox, Ar.Issue.Compose.Hint.Title);

        BodyLabel.Text = Ar.Issue.Compose.Body;
        AutomationProperties.SetName(BodyBox, Ar.Issue.Compose.Body);
        AutomationProperties.SetHelpText(BodyBox, Ar.Issue.Compose.Hint.Body);

        LabelsLabel.Text = Ar.Issue.Compose.Labels;
        AutomationProperties.SetName(LabelList, Ar.Issue.Compose.Labels);
        AutomationProperties.SetHelpText(LabelList, Ar.Issue.Compose.Hint.Labels);

        AssigneeLabel.Text = Ar.Issue.Compose.Assignee;
        AutomationProperties.SetName(AssigneeCombo, Ar.Issue.Compose.Assignee);
        AutomationProperties.SetHelpText(AssigneeCombo, Ar.Issue.Compose.Hint.Assignee);

        CreateButton.Content = Ar.Issue.Compose.Create;
        AutomationProperties.SetName(CreateButton, Ar.Issue.Compose.Create);

        PreviewButton.Content = Ar.Issue.Preview.Show;
        AutomationProperties.SetName(PreviewButton, Ar.Issue.Preview.Show);
        AutomationProperties.SetHelpText(PreviewButton, Ar.Issue.Preview.Hint);

        PreviewHeading.Text = Ar.Issue.Preview.Title;
        AutomationProperties.SetName(PreviewPane, Ar.Issue.Preview.Title);

        AttachHeading.Text = Ar.Issue.Attach.Title;
        AttachHint.Text = Ar.Issue.Attach.Hint;
        AutomationProperties.SetName(AttachList, Ar.Issue.Attach.List);

        AddAttachmentButton.Content = Ar.Issue.Attach.Add;
        AutomationProperties.SetName(AddAttachmentButton, Ar.Issue.Attach.Add);

        RemoveAttachmentButton.Content = Ar.Issue.Attach.Remove;
        AutomationProperties.SetName(RemoveAttachmentButton, Ar.Issue.Attach.Remove);

        AttachNote.Text = Ar.Issue.Attach.NoUpload;

        HintText.Text = Ar.Issue.Compose.Hint.Form;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        // The first choice is the honest default: an issue with no assignee is what GitHub creates when
        // none is asked for, so the form starts there instead of picking an account for the user.
        AssigneeCombo.Items.Add(Ar.Issue.Compose.NoAssignee);
        AssigneeCombo.SelectedIndex = 0;

        CreateButton.Click += (_, _) => _ = CreateAsync();
        PreviewButton.Click += (_, _) => ShowPreview();
        AddAttachmentButton.Click += (_, _) => AddAttachment();
        RemoveAttachmentButton.Click += (_, _) => RemoveAttachment();
        AttachList.SelectionChanged += (_, _) => UpdateAttachmentButtons();

        UpdateAttachmentButtons();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.IssueCompose;

    /// <inheritdoc />
    public string AccessibleName => Ar.Issue.Compose.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>
    /// No screen-level shortcut writes anything. The only way an issue is created is the button below the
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

        return LoadOptionsAsync(ct);
    }

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Issue.Compose.Loading);

        try
        {
            var options = await _context.Runner
                .RunAsync(
                    IssueOperations.Compose,
                    token => _context.Issues.GetComposerOptionsAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            FillOptions(options);

            // A repository with no labels says so instead of leaving an empty list that looks like a
            // failed load. Either way the form is ready, and the sentence the reader hears is the same
            // one the status line holds.
            var ready = options.Labels.Count == 0 ? Ar.Issue.Compose.NoLabels : Ar.Issue.Compose.Ready;
            ShowStatus(ready);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(ready, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            // The form is still usable: a title and a description need nothing from this request. The
            // sentence says what is missing, so an empty label list is never mistaken for a repository
            // that has no labels.
            ShowOptionsUnavailable(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void FillOptions(IssueComposerOptions options)
    {
        LabelList.Items.Clear();

        foreach (var label in options.Labels)
        {
            LabelList.Items.Add(label);
        }

        AssigneeCombo.Items.Clear();
        AssigneeCombo.Items.Add(Ar.Issue.Compose.NoAssignee);

        foreach (var login in options.Assignees)
        {
            AssigneeCombo.Items.Add(login);
        }

        AssigneeCombo.SelectedIndex = 0;
    }

    private void ShowOptionsUnavailable(GitHubException failure)
    {
        LabelList.Items.Clear();
        AssigneeCombo.Items.Clear();
        AssigneeCombo.Items.Add(Ar.Issue.Compose.NoAssignee);
        AssigneeCombo.SelectedIndex = 0;

        var message = Ar.Issue.Compose.OptionsFailed;
        ShowStatus(message);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Polite));
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
    }

    private async Task CreateAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var draft = ReadDraft();

        if (draft.IsMissingTitle)
        {
            // Nothing is sent: the app says what is missing and puts focus where the reader can fix it.
            ShowStatus(Ar.Issue.Write.NoTitle);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Write.NoTitle, AnnouncementPriority.Assertive));
            TitleBox.Focus();
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Write.ConfirmCreate,
            IssueText.ConfirmCreate(draft, _repository.FullName),
            Ar.Issue.Compose.Create);

        if (!confirmed)
        {
            CreateButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Issue.Write.Sending);

        try
        {
            var created = await _context.Runner
                .RunAsync(
                    IssueOperations.Create,
                    token => _context.Issues.CreateIssueAsync(_repository.Owner, _repository.Name, draft, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            // The one sentence the user hears after a creation: what exists and where, with its number.
            var sentence = IssueText.Created(created.Number, _repository.FullName);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Assertive));

            ReportWhatGitHubDidNotApply(draft, created);

            // The created issue is opened, so the reader can hear what actually landed on GitHub.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.IssueDetail,
                ShellRegionId.Detail,
                Ar.Issue.View.Title,
                new IssueDetailParameter(_repository.Owner, _repository.Name, created.Number)));
        }
        catch (GitHubException failure)
        {
            var message = IssueText.CreateFailed(failure.Error);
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
            _busy = false;
            SetFormEnabled(true);
        }
    }

    /// <summary>
    /// GitHub drops labels and assignees without push access and still answers 201, so a success sentence
    /// alone would leave a reader believing the labels are on the issue. Each one it did not apply is said
    /// in its own Arabic sentence, politely, right after the completion sentence.
    /// </summary>
    private void ReportWhatGitHubDidNotApply(NewIssueDraft draft, CreatedIssue created)
    {
        var missingLabels = draft.Labels
            .Where(label => !created.Labels.Contains(label, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (missingLabels.Count > 0)
        {
            Announce(IssueText.DroppedLabels(missingLabels));
        }

        if (!string.IsNullOrWhiteSpace(draft.Assignee)
            && !created.Assignees.Contains(draft.Assignee!, StringComparer.OrdinalIgnoreCase))
        {
            Announce(IssueText.DroppedAssignee(draft.Assignee!));
        }
    }

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private NewIssueDraft ReadDraft()
    {
        var labels = new List<string>();

        foreach (var item in LabelList.SelectedItems)
        {
            if (item is string label)
            {
                labels.Add(label);
            }
        }

        var assignee = AssigneeCombo.SelectedIndex > 0 ? AssigneeCombo.SelectedItem as string : null;

        // The attachment list becomes the last section of the description, so what is posted is exactly
        // what the form shows. With no attachment the text is sent untouched.
        var body = IssueAttachments.AppendToBody(BodyBox.Text, _attachments);

        return new NewIssueDraft(TitleBox.Text, body, labels, assignee);
    }

    private void SetFormEnabled(bool enabled)
    {
        TitleBox.IsEnabled = enabled;
        BodyBox.IsEnabled = enabled;
        LabelList.IsEnabled = enabled;
        AssigneeCombo.IsEnabled = enabled;
        CreateButton.IsEnabled = enabled;
        PreviewButton.IsEnabled = enabled;
        AddAttachmentButton.IsEnabled = enabled;
        RemoveAttachmentButton.IsEnabled = enabled && AttachList.SelectedItem is AttachmentRow;
    }

    /// <summary>The description as the reader will hear it, with every formatting mark said in words.</summary>
    private void ShowPreview()
    {
        if (MarkdownPreview.IsEmpty(BodyBox.Text))
        {
            PreviewPane.SetReadableText(Ar.Issue.Preview.Empty);
            ShowStatus(Ar.Issue.Preview.Empty);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Preview.Empty, AnnouncementPriority.Polite));
            return;
        }

        PreviewPane.SetReadableText(MarkdownPreview.RenderText(BodyBox.Text));
        ShowStatus(Ar.Issue.Preview.Hint);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Preview.Hint, AnnouncementPriority.Polite));
    }

    /// <summary>
    /// Adds one file to the description's attachment list. The file is checked for existence and for the
    /// size GitHub allows; the address is asked for separately, because GitHub's API cannot upload it and
    /// the app will not pretend otherwise.
    /// </summary>
    private void AddAttachment()
    {
        var path = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Attach.Add,
            Ar.Issue.Attach.PickPrompt,
            string.Empty);

        if (path is null)
        {
            AddAttachmentButton.Focus();
            return;
        }

        var address = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Attach.Address,
            Ar.Issue.Attach.AddressPrompt,
            string.Empty);

        if (!IssueAttachments.TryAdd(path, address, out var attachment, out var problem) || attachment is null)
        {
            var message = IssueEditText.AttachmentProblem(problem, path);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            AddAttachmentButton.Focus();
            return;
        }

        _attachments.Add(attachment);
        AttachList.Items.Add(new AttachmentRow(attachment));
        UpdateAttachmentButtons();

        var added = Strings.Format(Ar.Issue.Attach.Added, Bidi.Isolate(attachment.FileName));
        ShowStatus(attachment.HasUrl ? added : added + Environment.NewLine + Ar.Issue.Attach.NoUpload);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(added, AnnouncementPriority.Polite));
    }

    private void RemoveAttachment()
    {
        if (AttachList.SelectedItem is not AttachmentRow row)
        {
            return;
        }

        _attachments.Remove(row.Attachment);
        AttachList.Items.Remove(row);
        UpdateAttachmentButtons();

        var removed = Strings.Format(Ar.Issue.Attach.Removed, Bidi.Isolate(row.Attachment.FileName));
        ShowStatus(removed);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(removed, AnnouncementPriority.Polite));
    }

    private void UpdateAttachmentButtons()
    {
        RemoveAttachmentButton.IsEnabled = !_busy && AttachList.SelectedItem is AttachmentRow;
        AddAttachmentButton.IsEnabled = !_busy;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        LabelList.Items.Clear();
        AssigneeCombo.Items.Clear();
        AssigneeCombo.Items.Add(Ar.Issue.Compose.NoAssignee);
        AssigneeCombo.SelectedIndex = 0;
        HintText.Text = Ar.Issue.Compose.Demo;
        ShowStatus(Ar.Issue.Compose.Demo);
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.Issue.Compose.Demo, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One attachment row: its file name, its size and whether it already has an address.</summary>
    private sealed class AttachmentRow
    {
        public AttachmentRow(IssueAttachment attachment)
        {
            Attachment = attachment;
            Spoken = IssueEditText.DescribeAttachment(attachment);
            Title = Bidi.Isolate(attachment.FileName);
            Metadata = attachment.HasUrl ? Bidi.Isolate(attachment.Url!) : Ar.Issue.Attach.Item.NotLinked;
            Badges = Array.Empty<string>();
        }

        public IssueAttachment Attachment { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => Spoken;
    }
}
