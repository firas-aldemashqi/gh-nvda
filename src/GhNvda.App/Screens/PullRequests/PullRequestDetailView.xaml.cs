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
using GhNvda.Services.Code;
using GhNvda.Services.PullRequests;

namespace GhNvda.App.Screens.PullRequests;

/// <summary>
/// One pull request: what it says, who opened it, the two branches, the review decision, the checks and
/// the merge state, then its conversation, its commits and its changed files with the diff of the file
/// the reader is on. It also submits a review and asks for a merge.
///
/// Two rules shape the merge half of this screen, and both come from the user:
///   merge is irreversible, so it is never one keystroke. The button is the last thing in the tab order,
///   it has no shortcut, it is not a default button, and pressing it asks a question that names the two
///   branches, the method and what the checks said before anything leaves the machine;
///   a merge that GitHub would refuse is not offered at all. <see cref="MergePlanner"/> decides, and a
///   conflict, a branch that is behind, a failed check, a draft, a missing approval or a request for
///   changes is said in Arabic instead of a merge button that would fail.
/// </summary>
public partial class PullRequestDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly PullRequestDetailParameter _parameter;
    private readonly List<string> _conversationBodies = new();

    private PullRequestDetail? _detail;
    private MergePlan? _plan;
    private bool _busy;

    /// <summary>Creates the screen for one pull request.</summary>
    public PullRequestDetailView(ScreenContext context, PullRequestDetailParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        DescriptionTitleText.Text = Ar.Pr.Detail.Description.Title;
        ConversationTitleText.Text = Ar.Pr.Detail.Conversation.Title;
        CommitsTitleText.Text = Ar.Pr.Detail.Commits.Title;
        FilesTitleText.Text = Ar.Pr.Detail.Files.Title;
        DiffTitleText.Text = Ar.Pr.Detail.Diff.Title;
        ReviewTitleText.Text = Ar.Pr.Review.Title;

        MergeTitleText.Text = Ar.Pr.Merge.Button;

        AutomationProperties.SetName(MetadataPane, Ar.Pr.Detail.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Pr.Detail.Hint.Read);
        AutomationProperties.SetName(DescriptionPane, Ar.Pr.Detail.Description.Title);
        AutomationProperties.SetName(ConversationList, Ar.Pr.Detail.Conversation.Title);
        AutomationProperties.SetName(MessagePane, Ar.Pr.Detail.Conversation.Body);
        AutomationProperties.SetName(CommitList, Ar.Pr.Detail.Commits.Title);
        AutomationProperties.SetName(FileList, Ar.Pr.Detail.Files.Title);
        AutomationProperties.SetHelpText(FileList, Ar.Code.Commit.Diff.Hint);
        AutomationProperties.SetName(DiffView, Ar.Pr.Detail.Diff.Title);
        AutomationProperties.SetHelpText(DiffView, Ar.Code.Commit.Diff.Hint);
        AutomationProperties.SetName(ReviewBodyBox, Ar.Pr.Review.Body.Title);
        AutomationProperties.SetHelpText(ReviewBodyBox, Ar.Pr.Review.Body.Hint);
        AutomationProperties.SetName(MergeStatePane, Ar.Pr.Merge.Button);
        AutomationProperties.SetHelpText(MergeStatePane, Ar.Pr.Merge.Confirm.Warning);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        ApproveButton.Content = Ar.Pr.Review.Submit.Approve;
        AutomationProperties.SetName(ApproveButton, Ar.Pr.Review.Submit.Approve);
        RequestChangesButton.Content = Ar.Pr.Review.Submit.RequestChanges;
        AutomationProperties.SetName(RequestChangesButton, Ar.Pr.Review.Submit.RequestChanges);
        CommentButton.Content = Ar.Pr.Review.Submit.Comment;
        AutomationProperties.SetName(CommentButton, Ar.Pr.Review.Submit.Comment);

        MergeButton.Content = Ar.Pr.Merge.Button;
        AutomationProperties.SetName(MergeButton, Ar.Pr.Merge.Button);
        AutomationProperties.SetHelpText(MergeButton, Ar.Pr.Merge.Confirm.Warning);

        ConversationList.SelectionChanged += OnConversationSelected;
        CommitList.SelectionChanged += OnCommitSelected;
        FileList.SelectionChanged += OnFileSelected;

        ApproveButton.Click += (_, _) => _ = SubmitReviewAsync(PullRequestReviewVerdict.Approve);
        RequestChangesButton.Click += (_, _) => _ = SubmitReviewAsync(PullRequestReviewVerdict.RequestChanges);
        CommentButton.Click += (_, _) => _ = SubmitReviewAsync(PullRequestReviewVerdict.Comment);
        MergeButton.Click += (_, _) => _ = MergeAsync();
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.PullRequestDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Pr.Detail.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        // Merge has no shortcut on purpose: an irreversible call is never one keystroke.
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadDetailAsync(announceLoaded: true, ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId))
        {
            return false;
        }

        if (elementId.StartsWith("message:", StringComparison.Ordinal))
        {
            return FocusRow(ConversationList, "message:", elementId);
        }

        if (elementId.StartsWith("prfile:", StringComparison.Ordinal))
        {
            return FocusRow(FileList, "prfile:", elementId);
        }

        return false;
    }

    private bool FocusRow(ListBox list, string prefix, string elementId)
    {
        var index = IndexOf(list, prefix, elementId);

        if (index < 0)
        {
            return false;
        }

        list.SelectedIndex = index;
        list.ScrollIntoView(list.Items[index]);
        list.UpdateLayout();

        return list.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
            ? item.Focus()
            : list.Focus();
    }

    private static int IndexOf(ListBox list, string prefix, string elementId)
    {
        for (var index = 0; index < list.Items.Count; index++)
        {
            var id = prefix + NumberText.Format(index);

            if (string.Equals(id, elementId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private async Task LoadDetailAsync(bool announceLoaded, CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Pr.Detail.Loading);
        DescriptionPane.SetReadableText(string.Empty);
        ConversationList.Items.Clear();
        _conversationBodies.Clear();
        MessagePane.SetReadableText(string.Empty);
        CommitList.Items.Clear();
        FileList.Items.Clear();
        DiffView.SetReadableText(string.Empty);
        MergeStatePane.SetReadableText(string.Empty);
        MergeButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Pr.Detail.Loading);

        try
        {
            var detail = await Context.Runner
                .RunAsync(
                    PullRequestOperations.Detail,
                    token => Context.PullRequests.GetPullRequestAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Number,
                        token),
                    ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowNotFound();
                return;
            }

            ShowDetail(detail, announceLoaded);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void ShowDetail(PullRequestDetail detail, bool announceLoaded)
    {
        var plan = MergePlanner.PlanFor(detail);

        _detail = detail;
        _plan = plan;

        TitleText.Text = PullRequestText.Heading(detail);
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, PullRequestText.MetadataLines(detail)));
        DescriptionPane.SetReadableText(detail.Body.Length == 0 ? Ar.Pr.Detail.Description.Empty : detail.Body);

        ShowConversation(detail);
        ShowCommits(detail);
        ShowFiles(detail);
        ShowMergeArea(detail, plan);

        if (!announceLoaded)
        {
            return;
        }

        var loaded = Strings.Format(Ar.Pr.Detail.Loaded, Bidi.Isolate(NumberText.Format(detail.Number)));
        ShowStatus(loaded);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(loaded, AnnouncementPriority.Polite));
    }

    private void ShowConversation(PullRequestDetail detail)
    {
        _conversationBodies.Clear();

        if (detail.Comments.Count == 0 && detail.Reviews.Count == 0)
        {
            ConversationList.Visibility = Visibility.Collapsed;
            MessagePane.SetReadableText(Ar.Pr.Detail.Conversation.Empty);
            return;
        }

        ConversationList.Visibility = Visibility.Visible;

        for (var index = 0; index < detail.Comments.Count; index++)
        {
            var comment = detail.Comments[index];
            ConversationList.Items.Add(new ConversationRow(PullRequestText.DescribeComment(index, comment)));
            _conversationBodies.Add(comment.Body);
        }

        for (var index = 0; index < detail.Reviews.Count; index++)
        {
            var review = detail.Reviews[index];
            ConversationList.Items.Add(new ConversationRow(PullRequestText.DescribeReview(index, review)));
            _conversationBodies.Add(review.Body);
        }

        ConversationList.SelectedIndex = 0;
    }

    private void ShowCommits(PullRequestDetail detail)
    {
        foreach (var commit in detail.Commits)
        {
            CommitList.Items.Add(new CommitRow(PullRequestText.DescribeCommit(commit)));
        }

        if (detail.Commits.Count == 0)
        {
            CommitList.Items.Add(new CommitRow(Ar.Pr.Detail.Commits.Empty));
        }
    }

    private void ShowFiles(PullRequestDetail detail)
    {
        foreach (var file in detail.Files)
        {
            FileList.Items.Add(new FileRow(file, CodeText.DescribeChangedFile(file)));
        }

        if (detail.Files.Count == 0)
        {
            FileList.Items.Add(new FileRow(null, Ar.Pr.Detail.Files.Empty));
            DiffView.SetReadableText(string.Empty);
            return;
        }

        FileList.SelectedIndex = 0;
    }

    /// <summary>
    /// The merge half of the screen: either what a merge would do, with the button that asks, or the
    /// reasons it is not offered and no button at all.
    /// </summary>
    private void ShowMergeArea(PullRequestDetail detail, MergePlan plan)
    {
        if (!plan.CanMerge)
        {
            var lines = new List<string> { Ar.Pr.Merge.NotPossible };

            foreach (var blocker in plan.Blockers)
            {
                lines.Add(PullRequestText.BlockerLine(blocker));
            }

            MergeStatePane.SetReadableText(string.Join(Environment.NewLine, lines));
            MergeButton.Visibility = Visibility.Collapsed;
            return;
        }

        MergeStatePane.SetReadableText(string.Join(Environment.NewLine, PullRequestText.MergePlanLines(plan)));
        MergeButton.Visibility = Visibility.Visible;
        MergeButton.IsEnabled = !_busy;
    }

    private void OnConversationSelected(object sender, SelectionChangedEventArgs e)
    {
        var index = ConversationList.SelectedIndex;

        if (index < 0 || index >= _conversationBodies.Count)
        {
            return;
        }

        var body = _conversationBodies[index];
        MessagePane.SetReadableText(body.Length == 0 ? Ar.Pr.Detail.Conversation.NoBody : body);

        if (ConversationList.SelectedItem is ConversationRow row)
        {
            ShowStatus(row.Text);
        }

        Context.RecordFocus(PullRequestText.ConversationFocusId(index));
    }

    private void OnCommitSelected(object sender, SelectionChangedEventArgs e)
    {
        if (CommitList.SelectedItem is CommitRow row)
        {
            ShowStatus(row.Text);
        }
    }

    private void OnFileSelected(object sender, SelectionChangedEventArgs e)
    {
        if (FileList.SelectedItem is not FileRow row || row.File is null)
        {
            return;
        }

        var diff = CodeText.UnifiedDiff(row.File);

        if (diff.Length == 0)
        {
            DiffView.SetReadableText(Ar.Pr.Detail.Diff.Empty);
        }
        else
        {
            DiffView.SetDiff(diff);
        }

        ShowStatus(row.Text);
        Context.RecordFocus(PullRequestText.FileFocusId(FileList.SelectedIndex));
    }

    private async Task SubmitReviewAsync(PullRequestReviewVerdict verdict)
    {
        if (_busy || Context.IsDemoSession)
        {
            return;
        }

        var body = ReviewBodyBox.Text ?? string.Empty;

        // GitHub refuses a comment with no text, and a request for changes with no reason is not a
        // review: both are refused here, in Arabic, before anything is sent.
        if (verdict != PullRequestReviewVerdict.Approve && body.Trim().Length == 0)
        {
            ShowStatus(Ar.Pr.Review.Body.Required);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Review.Body.Required, AnnouncementPriority.Assertive));
            ReviewBodyBox.Focus();
            return;
        }

        var question = Strings.Format(
            Ar.Pr.Review.Confirm.Question,
            PullRequestText.VerdictName(verdict),
            Bidi.Isolate(NumberText.Format(_parameter.Number)));

        if (!ConfirmDialog.Ask(Window.GetWindow(this), Ar.Pr.Review.Confirm.Title, question, PullRequestText.VerdictAction(verdict)))
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Common.Loading);

        try
        {
            var result = await Context.Runner
                .RunAsync(
                    PullRequestOperations.Review,
                    token => Context.PullRequests.SubmitReviewAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Number,
                        verdict,
                        body,
                        token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var submitted = Strings.Format(Ar.Pr.Review.Submitted, PullRequestText.ReviewStateName(result.State));
            ReviewBodyBox.Text = string.Empty;
            ShowStatus(submitted);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(submitted, AnnouncementPriority.Polite));
            await LoadDetailAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            // A failed review says so, and nothing on the screen reads as if it had been sent.
            var message = Strings.Format(Ar.Pr.Review.Failed, ErrorText.Body(failure.Error));
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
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

    private async Task MergeAsync()
    {
        if (_busy || _detail is null || _plan is null || Context.IsDemoSession)
        {
            return;
        }

        var plan = _plan;

        // The plan is recomputed from the pull request in hand, and a merge that GitHub would refuse is
        // not offered: this is the second gate, in case the button was clicked after a refresh.
        if (!plan.CanMerge)
        {
            ShowMergeArea(_detail, plan);
            ShowStatus(Ar.Pr.Merge.NotPossible);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Merge.NotPossible, AnnouncementPriority.Assertive));
            return;
        }

        var question = string.Join(Environment.NewLine, PullRequestText.MergePlanLines(plan))
            + Environment.NewLine
            + Environment.NewLine
            + Ar.Pr.Merge.Confirm.Warning;

        // The deliberate step: a question that names both branches and the method, and a confirm button
        // the reader has to reach for. Escape and the default answer both mean no.
        if (!ConfirmDialog.Ask(Window.GetWindow(this), Ar.Pr.Merge.Confirm.Title, question, Ar.Pr.Merge.Confirm.Yes))
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Pr.Merge.Merging);

        try
        {
            var result = await Context.Runner
                .RunAsync(
                    PullRequestOperations.Merge,
                    token => Context.PullRequests.MergeAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Number,
                        plan.Method,
                        token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var merged = Strings.Format(
                Ar.Pr.Merge.Merged,
                Bidi.Isolate(NumberText.Format(_parameter.Number)),
                Bidi.Isolate(result.MergeSha));

            ShowStatus(merged);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(merged, AnnouncementPriority.Assertive));
            MergeButton.Visibility = Visibility.Collapsed;

            await LoadDetailAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            // The merge did not happen. The sentence says so, and the error dialog carries the rest.
            var message = Strings.Format(Ar.Pr.Merge.Failed, ErrorText.Body(failure.Error));
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);

            if (_detail is not null && _plan is not null)
            {
                ShowMergeArea(_detail, _plan);
            }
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

        ApproveButton.IsEnabled = !busy;
        RequestChangesButton.IsEnabled = !busy;
        CommentButton.IsEnabled = !busy;
        MergeButton.IsEnabled = !busy && _plan is { CanMerge: true };
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Pr.Detail.Error.NotFound);
        DescriptionPane.SetReadableText(string.Empty);
        DiffView.SetReadableText(string.Empty);
        MergeStatePane.SetReadableText(string.Empty);
        MergeButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Pr.Detail.Error.NotFound);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Detail.Error.NotFound, AnnouncementPriority.Assertive));
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadDetailAsync(announceLoaded: true, CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One row of the conversation: a comment or a review, with its sentence.</summary>
    private sealed class ConversationRow
    {
        public ConversationRow(string text) => Text = text;

        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>One row of the commits list.</summary>
    private sealed class CommitRow
    {
        public CommitRow(string text) => Text = text;

        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>One row of the changed files, with the file the diff pane reads.</summary>
    private sealed class FileRow
    {
        public FileRow(ChangedFile? file, string text)
        {
            File = file;
            Text = text;
        }

        public ChangedFile? File { get; }

        public string Text { get; }

        public override string ToString() => Text;
    }
}
