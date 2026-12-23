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
/// the merge state, then its conversation, its review conversations, its commits and its changed files
/// with the diff of the file the reader is on. It also comments on one line of that diff, suggests a
/// change, asks an account or a team for a review, resolves a review conversation, submits a review and
/// asks for a merge.
///
/// Two rules shape the merge half of this screen, and both come from the user:
///   merge is irreversible, so it is never one keystroke. The button is the last thing in the tab order,
///   it has no shortcut, it is not a default button, and pressing it asks a question that names the two
///   branches, the method and what the checks said before anything leaves the machine;
///   a merge that GitHub would refuse is not offered at all. <see cref="MergePlanner"/> decides, and a
///   conflict, a branch that is behind, a failed check, a draft, a missing approval or a request for
///   changes is said in Arabic instead of a merge button that would fail.
///
/// The line a comment lands on is the line the caret is on inside the diff pane. That is why the pane is
/// a real editable-caret field and not a picture of a diff: the reader moves with the arrow keys, hears
/// the line, and the screen says which line a comment would go to before anything is sent.
/// </summary>
public partial class PullRequestDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly PullRequestDetailParameter _parameter;
    private readonly List<string> _conversationBodies = new();
    private List<PullRequestReviewThread> _threads = new();

    private PullRequestDetail? _detail;
    private MergePlan? _plan;
    private IReadOnlyList<DiffLine> _diffLines = Array.Empty<DiffLine>();
    private DiffLine? _targetLine;
    private ChangedFile? _currentFile;
    private bool _busy;

    /// <summary>Creates the screen for one pull request.</summary>
    public PullRequestDetailView(ScreenContext context, PullRequestDetailParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        DescriptionTitleText.Text = Ar.Pr.Detail.Description.Title;
        ConversationTitleText.Text = Ar.Pr.Detail.Conversation.Title;
        ThreadsTitleText.Text = Ar.Pr.Threads.Title;
        CommitsTitleText.Text = Ar.Pr.Detail.Commits.Title;
        FilesTitleText.Text = Ar.Pr.Detail.Files.Title;
        DiffTitleText.Text = Ar.Pr.Detail.Diff.Title;
        LineTitleText.Text = Ar.Pr.Line.Title;
        ReviewersTitleText.Text = Ar.Pr.Reviewers.Title;
        ReviewTitleText.Text = Ar.Pr.Review.Title;

        MergeTitleText.Text = Ar.Pr.Merge.Button;
        MethodLabel.Text = Ar.Pr.Merge.Method;

        AutomationProperties.SetName(MetadataPane, Ar.Pr.Detail.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Pr.Detail.Hint.Read);
        AutomationProperties.SetName(DescriptionPane, Ar.Pr.Detail.Description.Title);
        AutomationProperties.SetName(ConversationList, Ar.Pr.Detail.Conversation.Title);
        AutomationProperties.SetName(MessagePane, Ar.Pr.Detail.Conversation.Body);
        AutomationProperties.SetName(ThreadList, Ar.Pr.Threads.Title);
        AutomationProperties.SetHelpText(ThreadList, Ar.Pr.Threads.Hint);
        AutomationProperties.SetName(ThreadPane, Ar.Pr.Threads.Body);
        AutomationProperties.SetName(CommitList, Ar.Pr.Detail.Commits.Title);
        AutomationProperties.SetName(FileList, Ar.Pr.Detail.Files.Title);
        AutomationProperties.SetHelpText(FileList, Ar.Code.Commit.Diff.Hint);
        AutomationProperties.SetName(DiffView, Ar.Pr.Detail.Diff.Title);
        AutomationProperties.SetHelpText(DiffView, Ar.Pr.Line.Hint.Pick);
        AutomationProperties.SetName(LineTargetPane, Ar.Pr.Line.Target.Title);
        AutomationProperties.SetHelpText(LineTargetPane, Ar.Pr.Line.Hint.Pick);
        AutomationProperties.SetName(LineBodyBox, Ar.Pr.Line.Body);
        AutomationProperties.SetHelpText(LineBodyBox, Ar.Pr.Line.Hint.Body);
        AutomationProperties.SetName(ReviewersPane, Ar.Pr.Reviewers.Current);
        AutomationProperties.SetName(ReviewerUserList, Ar.Pr.Reviewers.Users);
        AutomationProperties.SetHelpText(ReviewerUserList, Ar.Pr.Reviewers.Hint.Users);
        AutomationProperties.SetName(ReviewerTeamList, Ar.Pr.Reviewers.Teams);
        AutomationProperties.SetHelpText(ReviewerTeamList, Ar.Pr.Reviewers.Hint.Teams);
        AutomationProperties.SetName(ReviewBodyBox, Ar.Pr.Review.Body.Title);
        AutomationProperties.SetHelpText(ReviewBodyBox, Ar.Pr.Review.Body.Hint);
        AutomationProperties.SetName(MergeStatePane, Ar.Pr.Merge.Button);
        AutomationProperties.SetHelpText(MergeStatePane, Ar.Pr.Merge.Confirm.Warning);
        AutomationProperties.SetName(MethodCombo, Ar.Pr.Merge.Method);
        AutomationProperties.SetHelpText(MethodCombo, Ar.Pr.Merge.Hint.Method);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        ResolveButton.Content = Ar.Pr.Threads.Resolve;
        AutomationProperties.SetName(ResolveButton, Ar.Pr.Threads.Resolve);

        LineCommentButton.Content = Ar.Pr.Line.Comment.Add;
        AutomationProperties.SetName(LineCommentButton, Ar.Pr.Line.Comment.Add);
        SuggestButton.Content = Ar.Pr.Line.Suggest.Action;
        AutomationProperties.SetName(SuggestButton, Ar.Pr.Line.Suggest.Action);

        LoadReviewersButton.Content = Ar.Pr.Reviewers.Load;
        AutomationProperties.SetName(LoadReviewersButton, Ar.Pr.Reviewers.Load);
        RequestReviewButton.Content = Ar.Pr.Reviewers.Request;
        AutomationProperties.SetName(RequestReviewButton, Ar.Pr.Reviewers.Request);

        ApproveButton.Content = Ar.Pr.Review.Submit.Approve;
        AutomationProperties.SetName(ApproveButton, Ar.Pr.Review.Submit.Approve);
        RequestChangesButton.Content = Ar.Pr.Review.Submit.RequestChanges;
        AutomationProperties.SetName(RequestChangesButton, Ar.Pr.Review.Submit.RequestChanges);
        CommentButton.Content = Ar.Pr.Review.Submit.Comment;
        AutomationProperties.SetName(CommentButton, Ar.Pr.Review.Submit.Comment);

        MergeButton.Content = Ar.Pr.Merge.Button;
        AutomationProperties.SetName(MergeButton, Ar.Pr.Merge.Button);
        AutomationProperties.SetHelpText(MergeButton, Ar.Pr.Merge.Confirm.Warning);

        foreach (var method in PullRequestText.MergeMethods)
        {
            MethodCombo.Items.Add(new MethodChoice(method, PullRequestText.MethodName(method)));
        }

        ConversationList.SelectionChanged += OnConversationSelected;
        ThreadList.SelectionChanged += OnThreadSelected;
        CommitList.SelectionChanged += OnCommitSelected;
        FileList.SelectionChanged += OnFileSelected;
        DiffView.SelectionChanged += OnDiffSelectionChanged;
        MethodCombo.SelectionChanged += OnMethodChanged;

        ApproveButton.Click += (_, _) => _ = SubmitReviewAsync(PullRequestReviewVerdict.Approve);
        RequestChangesButton.Click += (_, _) => _ = SubmitReviewAsync(PullRequestReviewVerdict.RequestChanges);
        CommentButton.Click += (_, _) => _ = SubmitReviewAsync(PullRequestReviewVerdict.Comment);
        MergeButton.Click += (_, _) => _ = MergeAsync();
        ResolveButton.Click += (_, _) => _ = ToggleThreadAsync();
        LineCommentButton.Click += (_, _) => _ = AddLineCommentAsync(suggestion: false);
        SuggestButton.Click += (_, _) => _ = AddLineCommentAsync(suggestion: true);
        LoadReviewersButton.Click += (_, _) => _ = LoadReviewersAsync();
        RequestReviewButton.Click += (_, _) => _ = RequestReviewAsync();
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

        if (elementId.StartsWith("thread:", StringComparison.Ordinal))
        {
            return FocusRow(ThreadList, "thread:", elementId);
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
        ThreadList.Items.Clear();
        _threads = new List<PullRequestReviewThread>();
        ThreadPane.SetReadableText(string.Empty);
        ResolveButton.Visibility = Visibility.Collapsed;
        CommitList.Items.Clear();
        FileList.Items.Clear();
        DiffView.SetReadableText(string.Empty);
        _diffLines = Array.Empty<DiffLine>();
        _currentFile = null;
        LineTargetPane.SetReadableText(Ar.Pr.Line.None);
        ReviewersPane.SetReadableText(Ar.Pr.Reviewers.None);
        ReviewerUserList.Items.Clear();
        ReviewerTeamList.Items.Clear();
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
        ShowThreads(detail);
        ShowRequestedReviewers(detail);
        ShowCommits(detail);
        ShowFiles(detail);

        // The method chooser opens on the method GitHub would use, then the merge area is built from the
        // plan for that method, so the question and the call cannot describe two different merges.
        SelectMethod(plan.Method);
        ShowMergeArea(detail, _plan ?? plan);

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
            MethodCombo.IsEnabled = false;
            return;
        }

        MethodCombo.IsEnabled = !_busy;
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

        _currentFile = row.File;
        var diff = CodeText.UnifiedDiff(row.File);

        if (diff.Length == 0)
        {
            _diffLines = Array.Empty<DiffLine>();
            DiffView.SetReadableText(Ar.Pr.Detail.Diff.Empty);
        }
        else
        {
            // The parsed lines are kept, because the caret in the pane is an index into exactly this list:
            // the pane writes one output line per diff line, so the two never drift apart.
            _diffLines = DiffFormatter.Parse(diff);
            DiffView.SetDiff(diff);
        }

        UpdateLineTarget();
        ShowStatus(row.Text);
        Context.RecordFocus(PullRequestText.FileFocusId(FileList.SelectedIndex));
    }

    private void OnDiffSelectionChanged(object sender, RoutedEventArgs e) => UpdateLineTarget();

    private void OnMethodChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_detail is null)
        {
            return;
        }

        _plan = MergePlanner.PlanFor(_detail, SelectedMethod());
        ShowMergeArea(_detail, _plan);
    }

    private PullRequestMergeMethod SelectedMethod() =>
        MethodCombo.SelectedItem is MethodChoice choice
            ? choice.Method
            : _detail?.DefaultMergeMethod ?? PullRequestMergeMethod.Merge;

    private void SelectMethod(PullRequestMergeMethod method)
    {
        for (var index = 0; index < MethodCombo.Items.Count; index++)
        {
            if (MethodCombo.Items[index] is MethodChoice choice && choice.Method == method)
            {
                MethodCombo.SelectedIndex = index;
                return;
            }
        }

        MethodCombo.SelectedIndex = MethodCombo.Items.Count > 0 ? 0 : -1;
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

        // The plan is recomputed from the pull request in hand and the method on screen, and a merge that
        // GitHub would refuse is not offered: this is the second gate, in case the button was clicked
        // after a refresh or after the method changed.
        var plan = MergePlanner.PlanFor(_detail, SelectedMethod());

        if (!plan.CanMerge)
        {
            _plan = plan;
            ShowMergeArea(_detail, plan);
            ShowStatus(Ar.Pr.Merge.NotPossible);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Merge.NotPossible, AnnouncementPriority.Assertive));
            return;
        }

        _plan = plan;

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
            // The merge did not happen. The sentence names the reason GitHub gave, in Arabic, and the error
            // dialog carries the rest; GitHub's own English message never reaches the screen.
            var message = PullRequestText.MergeRefused(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);

            if (_detail is not null)
            {
                ShowMergeArea(_detail, plan);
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
        MethodCombo.IsEnabled = !busy && _plan is { CanMerge: true };
        ResolveButton.IsEnabled = !busy;
        LoadReviewersButton.IsEnabled = !busy;
        RequestReviewButton.IsEnabled = !busy;

        // The two line buttons depend on the line the caret is on, so they are re-decided rather than
        // switched on wholesale: a suggestion on a removed line must not come back as available after a
        // write, even though the write itself would be refused.
        UpdateLineTarget();
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Pr.Detail.Error.NotFound);
        DescriptionPane.SetReadableText(string.Empty);
        DiffView.SetReadableText(string.Empty);
        LineTargetPane.SetReadableText(Ar.Pr.Line.None);
        ReviewersPane.SetReadableText(Ar.Pr.Reviewers.None);
        MergeStatePane.SetReadableText(string.Empty);
        MergeButton.Visibility = Visibility.Collapsed;
        ResolveButton.Visibility = Visibility.Collapsed;
        ShowStatus(Ar.Pr.Detail.Error.NotFound);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Detail.Error.NotFound, AnnouncementPriority.Assertive));
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        ShowStatus(Ar.App.Demo.SignedOut);

        LineCommentButton.IsEnabled = false;
        SuggestButton.IsEnabled = false;
        ResolveButton.IsEnabled = false;
        LoadReviewersButton.IsEnabled = false;
        RequestReviewButton.IsEnabled = false;
        MethodCombo.IsEnabled = false;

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

    private void ShowThreads(PullRequestDetail detail)
    {
        _threads = detail.Threads.ToList();

        if (_threads.Count == 0)
        {
            ThreadList.Items.Clear();
            ThreadList.Visibility = Visibility.Collapsed;
            ThreadPane.SetReadableText(Ar.Pr.Threads.Empty);
            ResolveButton.Visibility = Visibility.Collapsed;
            return;
        }

        ThreadList.Visibility = Visibility.Visible;
        ResolveButton.Visibility = Visibility.Visible;
        RenderThreads(0);
    }

    /// <summary>
    /// Rebuilds the conversation rows from the threads in hand and keeps the reader on the same one. The
    /// rows are rebuilt rather than edited because a row's own name carries its state, and a name that
    /// says "open" over a resolved conversation is the kind of wrong a reader cannot see.
    /// </summary>
    private void RenderThreads(int selectIndex)
    {
        ThreadList.Items.Clear();

        for (var index = 0; index < _threads.Count; index++)
        {
            ThreadList.Items.Add(new ThreadRow(_threads[index], PullRequestText.DescribeThread(index, _threads[index])));
        }

        if (_threads.Count == 0)
        {
            ThreadPane.SetReadableText(Ar.Pr.Threads.Empty);
            ResolveButton.Visibility = Visibility.Collapsed;
            return;
        }

        ThreadList.SelectedIndex = Math.Clamp(selectIndex, 0, _threads.Count - 1);
        ShowThread(_threads[ThreadList.SelectedIndex]);
    }

    private void ShowThread(PullRequestReviewThread thread)
    {
        ThreadPane.SetReadableText(PullRequestText.ThreadBody(thread));

        // The one button says what pressing it does to the conversation in hand, so its label follows the
        // selection instead of naming one fixed direction.
        var action = PullRequestText.ResolveAction(thread);
        ResolveButton.Content = action;
        AutomationProperties.SetName(ResolveButton, action);
    }

    private void OnThreadSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ThreadList.SelectedItem is not ThreadRow row)
        {
            return;
        }

        ShowThread(row.Thread);
        ShowStatus(row.Text);
        Context.RecordFocus(PullRequestText.ThreadFocusId(ThreadList.SelectedIndex));
    }

    private void ShowRequestedReviewers(PullRequestDetail detail) =>
        ReviewersPane.SetReadableText(PullRequestText.RequestedReviewersLine(detail.RequestedReviewers));

    /// <summary>
    /// The line a comment would land on: the line the caret is on inside the diff pane. A hunk header
    /// carries no line of either file, so it is not a target and the two buttons say nothing is selected.
    /// </summary>
    private void UpdateLineTarget()
    {
        _targetLine = null;

        if (_currentFile is null)
        {
            LineTargetPane.SetReadableText(Ar.Pr.Line.NoFile);
            LineCommentButton.IsEnabled = false;
            SuggestButton.IsEnabled = false;
            return;
        }

        if (_diffLines.Count == 0)
        {
            LineTargetPane.SetReadableText(Ar.Pr.Line.NoPatch);
            LineCommentButton.IsEnabled = false;
            SuggestButton.IsEnabled = false;
            return;
        }

        var index = CaretLineIndex();

        if (index < 0 || index >= _diffLines.Count || !PullRequestText.CanComment(_diffLines[index]))
        {
            LineTargetPane.SetReadableText(Ar.Pr.Line.None);
            LineCommentButton.IsEnabled = false;
            SuggestButton.IsEnabled = false;
            return;
        }

        var line = _diffLines[index];
        _targetLine = line;
        LineTargetPane.SetReadableText(PullRequestText.LineTarget(line));
        LineCommentButton.IsEnabled = !_busy;
        SuggestButton.IsEnabled = !_busy && PullRequestText.CanSuggest(line);
    }

    /// <summary>
    /// The diff line the caret is on, counted by the line breaks before the caret and not by the pane's
    /// layout: the pane wraps a long line onto several visual lines, and one wrapped line is still one
    /// line of the diff. A comment must land on the diff line, so the count comes from the text.
    /// </summary>
    private int CaretLineIndex()
    {
        var text = DiffView.Text ?? string.Empty;
        var caret = Math.Clamp(DiffView.CaretIndex, 0, text.Length);
        var index = 0;

        for (var position = 0; position < caret; position++)
        {
            if (text[position] == '\n')
            {
                index++;
            }
        }

        return index;
    }

    private async Task ToggleThreadAsync()
    {
        if (_busy || Context.IsDemoSession || ThreadList.SelectedItem is not ThreadRow row)
        {
            return;
        }

        var thread = row.Thread;
        var resolved = !thread.IsResolved;
        var index = ThreadList.SelectedIndex;

        SetBusy(true);
        ShowStatus(Ar.Common.Loading);

        try
        {
            var state = await Context.Runner
                .RunAsync(
                    PullRequestOperations.Thread,
                    token => Context.PullRequests.SetThreadResolvedAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Number,
                        thread.Id,
                        resolved,
                        token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            // The answer decides the row: a thread GitHub still reports as open is shown open, whatever was
            // asked for.
            var updated = thread.WithResolved(state.IsResolved);
            var position = _threads.FindIndex(candidate => string.Equals(candidate.Id, thread.Id, StringComparison.Ordinal));

            if (position >= 0)
            {
                _threads[position] = updated;
            }

            RenderThreads(index >= 0 ? index : position);

            var sentence = PullRequestText.ThreadStateChanged(state.IsResolved);
            ShowStatus(sentence);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = PullRequestText.ThreadFailed(failure.Error);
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

    /// <summary>
    /// One comment on one line, or one suggestion on it. Both are the same write to GitHub: a suggestion
    /// is a comment whose body carries GitHub's own suggestion block. Everything is checked here, in
    /// Arabic, before anything leaves the machine, and the question names the line and the file.
    /// </summary>
    private async Task AddLineCommentAsync(bool suggestion)
    {
        // The detail and the file are read once into locals: the checks below call out to the screen and
        // to dialogs, and a field read after those is not the same fact to the compiler or to a reader.
        var detail = _detail;
        var file = _currentFile;

        if (_busy || detail is null || Context.IsDemoSession)
        {
            return;
        }

        if (file is null)
        {
            ShowStatus(Ar.Pr.Line.NoFile);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Line.NoFile, AnnouncementPriority.Assertive));
            FileList.Focus();
            return;
        }

        if (_diffLines.Count == 0)
        {
            ShowStatus(Ar.Pr.Line.NoPatch);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Line.NoPatch, AnnouncementPriority.Assertive));
            return;
        }

        if (_targetLine is not { } line || !PullRequestText.CanComment(line))
        {
            ShowStatus(Ar.Pr.Line.None);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Line.None, AnnouncementPriority.Assertive));
            DiffView.Focus();
            return;
        }

        if (suggestion && !PullRequestText.CanSuggest(line))
        {
            ShowStatus(Ar.Pr.Line.Suggest.NotHere);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Line.Suggest.NotHere, AnnouncementPriority.Assertive));
            DiffView.Focus();
            return;
        }

        var path = file.Path;
        var lineNumber = PullRequestText.LineNumberOf(line);
        string body;

        if (suggestion)
        {
            // The editor opens on the line as it stands, because a suggestion is an edit of that line
            // rather than a new sentence about it.
            var replacement = TextEditorDialog.Ask(
                Window.GetWindow(this),
                Ar.Pr.Line.Suggest.Title,
                Ar.Pr.Line.Suggest.Prompt,
                line.Text);

            if (replacement is null)
            {
                DiffView.Focus();
                return;
            }

            if (replacement.Trim().Length == 0)
            {
                ShowStatus(Ar.Pr.Line.Suggest.Empty);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Line.Suggest.Empty, AnnouncementPriority.Assertive));
                return;
            }

            body = PullRequestText.SuggestionBody(replacement);
        }
        else
        {
            body = (LineBodyBox.Text ?? string.Empty).Trim();

            if (body.Length == 0)
            {
                ShowStatus(Ar.Pr.Line.Comment.Required);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Line.Comment.Required, AnnouncementPriority.Assertive));
                LineBodyBox.Focus();
                return;
            }
        }

        var question = suggestion
            ? PullRequestText.SuggestionQuestion(lineNumber, path)
            : PullRequestText.LineCommentQuestion(lineNumber, path);

        var confirmText = suggestion ? Ar.Pr.Line.Suggest.Action : Ar.Pr.Line.Comment.Add;

        if (!ConfirmDialog.Ask(Window.GetWindow(this), Ar.Pr.Line.Title, question, confirmText))
        {
            return;
        }

        var draft = new PullRequestLineCommentDraft(
            path,
            lineNumber,
            PullRequestText.SideOf(line),
            detail.HeadSha,
            body);

        SetBusy(true);
        ShowStatus(Ar.Common.Loading);

        try
        {
            var created = await Context.Runner
                .RunAsync(
                    PullRequestOperations.LineComment,
                    token => Context.PullRequests.AddLineCommentAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Number,
                        draft,
                        token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var sentence = suggestion
                ? PullRequestText.SuggestionSent(created.Line, created.Path)
                : PullRequestText.LineCommentSent(created.Line, created.Path);

            LineBodyBox.Text = string.Empty;
            ShowStatus(sentence);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Assertive));

            // The conversation the comment created belongs to the pull request now, so the screen reads it
            // again instead of presenting a list it knows is no longer whole.
            await LoadDetailAsync(announceLoaded: false, CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            var message = suggestion
                ? PullRequestText.SuggestionFailed(failure.Error)
                : PullRequestText.LineCommentFailed(failure.Error);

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

    private async Task LoadReviewersAsync()
    {
        if (_busy || Context.IsDemoSession)
        {
            return;
        }

        LoadReviewersButton.IsEnabled = false;
        ShowStatus(Ar.Pr.Reviewers.Loading);

        try
        {
            var candidates = await Context.Runner
                .RunAsync(
                    PullRequestOperations.Reviewers,
                    token => Context.PullRequests.GetReviewerCandidatesAsync(_parameter.Owner, _parameter.Name, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            FillReviewers(candidates);

            var message = candidates.IsEmpty ? Ar.Pr.Reviewers.NoCandidates : Ar.Pr.Reviewers.Loaded;
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = Ar.Pr.Reviewers.LoadFailed + Environment.NewLine + ErrorText.Body(failure.Error);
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
            LoadReviewersButton.IsEnabled = !_busy;
        }
    }

    private void FillReviewers(PullRequestReviewerCandidates candidates)
    {
        ReviewerUserList.Items.Clear();
        ReviewerTeamList.Items.Clear();

        foreach (var login in candidates.Users)
        {
            var text = PullRequestText.DescribeReviewer(PullRequestReviewer.User(login));
            ReviewerUserList.Items.Add(new ReviewerChoice(PullRequestReviewerKind.User, login, text));
        }

        foreach (var team in candidates.Teams)
        {
            var text = PullRequestText.DescribeReviewer(PullRequestReviewer.Team(team));
            ReviewerTeamList.Items.Add(new ReviewerChoice(PullRequestReviewerKind.Team, team, text));
        }
    }

    private async Task RequestReviewAsync()
    {
        var detail = _detail;

        if (_busy || detail is null || Context.IsDemoSession)
        {
            return;
        }

        var reviewers = new List<PullRequestReviewer>();
        var users = new List<string>();
        var teams = new List<string>();

        foreach (var item in ReviewerUserList.SelectedItems)
        {
            if (item is ReviewerChoice choice)
            {
                users.Add(choice.Name);
                reviewers.Add(PullRequestReviewer.User(choice.Name));
            }
        }

        foreach (var item in ReviewerTeamList.SelectedItems)
        {
            if (item is ReviewerChoice choice)
            {
                teams.Add(choice.Name);
                reviewers.Add(PullRequestReviewer.Team(choice.Name));
            }
        }

        if (reviewers.Count == 0)
        {
            ShowStatus(Ar.Pr.Reviewers.NoneSelected);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Pr.Reviewers.NoneSelected, AnnouncementPriority.Assertive));
            ReviewerUserList.Focus();
            return;
        }

        var question = PullRequestText.ReviewersQuestion(reviewers, _parameter.Number);

        if (!ConfirmDialog.Ask(Window.GetWindow(this), Ar.Pr.Reviewers.Confirm.Title, question, Ar.Pr.Reviewers.Request))
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Common.Loading);

        try
        {
            var accepted = await Context.Runner
                .RunAsync(
                    PullRequestOperations.Reviewers,
                    token => Context.PullRequests.RequestReviewersAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Number,
                        users,
                        teams,
                        token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            // What GitHub says it now asks, not what was selected: a reviewer GitHub did not accept is not
            // shown as asked.
            var updated = detail with { RequestedReviewers = accepted };
            _detail = updated;
            ShowRequestedReviewers(updated);

            ReviewerUserList.SelectedItems.Clear();
            ReviewerTeamList.SelectedItems.Clear();

            var sentence = PullRequestText.ReviewersSent(accepted);
            ShowStatus(sentence);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = PullRequestText.ReviewersFailed(failure.Error);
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

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One row of the conversation: a comment or a review, with its sentence.</summary>
    private sealed class ConversationRow
    {
        public ConversationRow(string text) => Text = text;

        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>One review conversation row, with the thread it stands for.</summary>
    private sealed class ThreadRow
    {
        public ThreadRow(PullRequestReviewThread thread, string text)
        {
            Thread = thread;
            Text = text;
        }

        public PullRequestReviewThread Thread { get; }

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

    /// <summary>One reviewer in the two lists: the row a reader hears, and the value GitHub takes.</summary>
    private sealed class ReviewerChoice
    {
        public ReviewerChoice(PullRequestReviewerKind kind, string name, string text)
        {
            Kind = kind;
            Name = name;
            Text = text;
        }

        public PullRequestReviewerKind Kind { get; }

        public string Name { get; }

        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>One merge method in the chooser.</summary>
    private sealed class MethodChoice
    {
        public MethodChoice(PullRequestMergeMethod method, string text)
        {
            Method = method;
            Text = text;
        }

        public PullRequestMergeMethod Method { get; }

        public string Text { get; }

        public override string ToString() => Text;
    }
}
