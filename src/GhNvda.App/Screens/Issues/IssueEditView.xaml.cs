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
/// The edit form of one issue: the title, the description, the labels and the assignees, with a preview of
/// the description and a step for the files the description should link to.
///
/// Why it is a screen of its own: an edit is a deliberate step over values that already exist, and it must
/// not be mistaken for the read-only detail or for the new-issue form. The form opens on the issue's own
/// values, never on empty fields, and nothing is sent until save is chosen and the question answered.
///
/// A failure keeps every character that was typed and says in Arabic what did not happen; a success says
/// what changed and where, then opens the issue again so the reader hears what GitHub actually holds.
/// </summary>
public partial class IssueEditView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly IssueEditParameter _issue;
    private readonly List<IssueAttachment> _attachments = new();
    private IssueDetail? _detail;
    private bool _busy;

    /// <summary>Creates the form for one issue.</summary>
    public IssueEditView(ScreenContext context, IssueEditParameter issue)
    {
        _context = context;
        _issue = issue;

        InitializeComponent();

        HeadingText.Text = Ar.Issue.Edit.Title;
        RepositoryLineText.Text = IssueText.RepositoryLine(issue.FullName);

        TitleLabel.Text = Ar.Issue.Edit.Field.Title;
        AutomationProperties.SetName(TitleBox, Ar.Issue.Edit.Field.Title);

        BodyLabel.Text = Ar.Issue.Edit.Field.Body;
        AutomationProperties.SetName(BodyBox, Ar.Issue.Edit.Field.Body);

        PreviewButton.Content = Ar.Issue.Preview.Show;
        AutomationProperties.SetName(PreviewButton, Ar.Issue.Preview.Show);
        AutomationProperties.SetHelpText(PreviewButton, Ar.Issue.Preview.Hint);

        PreviewHeading.Text = Ar.Issue.Preview.Title;
        AutomationProperties.SetName(PreviewPane, Ar.Issue.Preview.Title);

        LabelsLabel.Text = Ar.Issue.Edit.Field.Labels;
        AutomationProperties.SetName(LabelList, Ar.Issue.Edit.Field.Labels);
        AutomationProperties.SetHelpText(LabelList, Ar.Issue.Compose.Hint.Labels);

        AssigneesLabel.Text = Ar.Issue.Edit.Field.Assignees;
        AutomationProperties.SetName(AssigneeList, Ar.Issue.Edit.Field.Assignees);

        AttachHeading.Text = Ar.Issue.Attach.Title;
        AttachHint.Text = Ar.Issue.Attach.Hint;
        AutomationProperties.SetName(AttachList, Ar.Issue.Attach.List);

        AddAttachmentButton.Content = Ar.Issue.Attach.Add;
        AutomationProperties.SetName(AddAttachmentButton, Ar.Issue.Attach.Add);

        RemoveAttachmentButton.Content = Ar.Issue.Attach.Remove;
        AutomationProperties.SetName(RemoveAttachmentButton, Ar.Issue.Attach.Remove);

        AttachNote.Text = Ar.Issue.Attach.NoUpload;

        SaveButton.Content = Ar.Issue.Edit.Save;
        AutomationProperties.SetName(SaveButton, Ar.Issue.Edit.Save);

        CancelButton.Content = Ar.Issue.Edit.Cancel;
        AutomationProperties.SetName(CancelButton, Ar.Issue.Edit.Cancel);

        HintText.Text = Ar.Issue.Edit.Hint.Form;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        PreviewButton.Click += (_, _) => ShowPreview();
        AddAttachmentButton.Click += (_, _) => AddAttachment();
        RemoveAttachmentButton.Click += (_, _) => RemoveAttachment();
        SaveButton.Click += (_, _) => _ = SaveAsync();
        CancelButton.Click += (_, _) => BackToIssue();
        AttachList.SelectionChanged += (_, _) => UpdateAttachmentButtons();

        UpdateAttachmentButtons();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.IssueEdit;

    /// <inheritdoc />
    public string AccessibleName => Ar.Issue.Edit.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>
    /// No screen-level shortcut saves anything: the only way an edit is sent is the save button, so no key
    /// can post a draft by accident. Enter inside a field adds a line.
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

        return LoadAsync(ct, announce: true);
    }

    private async Task LoadAsync(CancellationToken ct, bool announce)
    {
        ShowStatus(Ar.Issue.Edit.Loading);

        try
        {
            var detail = await _context.Runner
                .RunAsync(
                    IssueOperations.Detail,
                    token => _context.Issues.GetIssueAsync(_issue.Owner, _issue.Name, _issue.Number, token),
                    ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowUnavailable(Ar.Issue.View.Error.NotFound);
                return;
            }

            _detail = detail;
            Fill(detail);

            var options = await _context.Runner
                .RunAsync(
                    IssueOperations.Compose,
                    token => _context.Issues.GetComposerOptionsAsync(_issue.Owner, _issue.Name, token),
                    ct)
                .ConfigureAwait(true);

            FillOptions(options, detail);

            if (announce)
            {
                ShowStatus(Ar.Issue.Edit.Ready);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Edit.Ready, AnnouncementPriority.Polite));
            }
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowUnavailable(Ar.Issue.View.Error.NotFound);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    /// <summary>The form opens on the issue's own values, so nothing has to be retyped and nothing is lost.</summary>
    private void Fill(IssueDetail detail)
    {
        HeadingText.Text = Ar.Issue.Edit.Title;
        TitleBox.Text = detail.Title;
        BodyBox.Text = detail.Body ?? string.Empty;
        PreviewPane.SetReadableText(MarkdownPreview.IsEmpty(detail.Body) ? Ar.Issue.Preview.Empty : MarkdownPreview.RenderText(detail.Body));

        // Editing needs write access, which GitHub reports on the issue itself; without it the form is
        // shown read-only with the reason instead of offering a save that would fail.
        if (!detail.ViewerCanUpdate)
        {
            SetFormEnabled(false);
            ShowStatus(Ar.Issue.Edit.NoPermission);
        }
    }

    private void FillOptions(IssueComposerOptions options, IssueDetail detail)
    {
        LabelList.Items.Clear();

        foreach (var label in options.Labels)
        {
            LabelList.Items.Add(label);
        }

        AssigneeList.Items.Clear();

        foreach (var login in options.Assignees)
        {
            AssigneeList.Items.Add(login);
        }

        // What the issue already carries is selected, including a label or an assignee this account can no
        // longer choose: leaving it in the list says it is still on the issue, which is the truth.
        SelectAll(LabelList, detail.Labels);
        SelectAll(AssigneeList, detail.Assignees);

        if (options.Labels.Count == 0)
        {
            ShowStatus(Ar.Issue.Compose.NoLabels);
        }
    }

    private static void SelectAll(ListBox list, IReadOnlyList<string> values)
    {
        for (var index = 0; index < list.Items.Count; index++)
        {
            if (list.Items[index] is not string candidate)
            {
                continue;
            }

            foreach (var value in values)
            {
                if (string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
                {
                    list.SelectedItems.Add(candidate);
                    break;
                }
            }
        }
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

        var text = MarkdownPreview.RenderText(BodyBox.Text);
        PreviewPane.SetReadableText(text);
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

    private async Task SaveAsync()
    {
        if (_busy || _context.IsDemoSession || _detail is null)
        {
            return;
        }

        var draft = ReadDraft();

        if (draft.IsMissingTitle)
        {
            ShowStatus(Ar.Issue.Write.NoTitle);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Write.NoTitle, AnnouncementPriority.Assertive));
            TitleBox.Focus();
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Edit.ConfirmSave,
            IssueEditText.ConfirmSave(draft, _issue.FullName, _issue.Number),
            Ar.Issue.Edit.Save);

        if (!confirmed)
        {
            SaveButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Issue.Write.Sending);

        try
        {
            var updated = await _context.Runner
                .RunAsync(
                    IssueOperations.Edit,
                    token => _context.Issues.UpdateIssueAsync(_issue.Owner, _issue.Name, _issue.Number, draft, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            _context.Logger.Info(IssueOperations.Edit, LogMessages.IssueEdited, updated.Number);

            var sentence = IssueEditText.Saved(_issue.Number, _issue.FullName);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Assertive));

            ReportWhatGitHubDidNotApply(draft, updated);
            ShowStatus(sentence);

            // The issue is opened again, so what the reader hears next is what GitHub actually holds.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.IssueDetail,
                ShellRegionId.Detail,
                Ar.Issue.View.Title,
                new IssueDetailParameter(_issue.Owner, _issue.Name, _issue.Number))).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            var message = IssueEditText.SaveFailed(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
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
            SetFormEnabled(true);
        }
    }

    /// <summary>
    /// GitHub drops labels and assignees without push access and still answers 200, so a success sentence
    /// alone would leave a reader believing they were applied. Each one it did not apply is said in its own
    /// sentence, right after the completion sentence.
    /// </summary>
    private void ReportWhatGitHubDidNotApply(IssueEditDraft draft, UpdatedIssue updated)
    {
        var missingLabels = draft.Labels
            .Where(label => !updated.Labels.Contains(label, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (missingLabels.Count > 0)
        {
            Announce(IssueText.DroppedLabels(missingLabels));
        }

        var missingAssignees = draft.Assignees
            .Where(login => !updated.Assignees.Contains(login, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (missingAssignees.Count > 0)
        {
            Announce(Strings.Format(Ar.Issue.Write.DroppedAssignee, Bidi.Isolate(IssueText.Join(missingAssignees))));
        }
    }

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    /// <summary>
    /// What the form holds, as one draft. The description carries the attachment list when there is one,
    /// so what is posted is exactly what the form shows.
    /// </summary>
    private IssueEditDraft ReadDraft()
    {
        var labels = new List<string>();

        foreach (var item in LabelList.SelectedItems)
        {
            if (item is string label)
            {
                labels.Add(label);
            }
        }

        var assignees = new List<string>();

        foreach (var item in AssigneeList.SelectedItems)
        {
            if (item is string login)
            {
                assignees.Add(login);
            }
        }

        var body = IssueAttachments.AppendToBody(BodyBox.Text, _attachments);

        return new IssueEditDraft(TitleBox.Text, body, labels, assignees);
    }

    private void BackToIssue()
    {
        _ = _context.Navigate(new NavigationEntry(
            ScreenIds.IssueDetail,
            ShellRegionId.Detail,
            Ar.Issue.View.Title,
            new IssueDetailParameter(_issue.Owner, _issue.Name, _issue.Number)));
    }

    private void ShowUnavailable(string message)
    {
        SetFormEnabled(false);
        ShowStatus(message);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        PreviewPane.SetReadableText(Ar.Issue.Compose.Demo);
        HintText.Text = Ar.Issue.Compose.Demo;
        ShowStatus(Ar.Issue.Compose.Demo);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Compose.Demo, AnnouncementPriority.Polite));
    }

    private void SetFormEnabled(bool enabled)
    {
        TitleBox.IsEnabled = enabled;
        BodyBox.IsEnabled = enabled;
        PreviewButton.IsEnabled = enabled;
        LabelList.IsEnabled = enabled;
        AssigneeList.IsEnabled = enabled;
        AddAttachmentButton.IsEnabled = enabled;
        RemoveAttachmentButton.IsEnabled = enabled && AttachList.SelectedItem is AttachmentRow;
        SaveButton.IsEnabled = enabled;
        CancelButton.IsEnabled = true;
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
