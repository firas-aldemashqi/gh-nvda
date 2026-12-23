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
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Issues;
using GhNvda.Services.Paging;
using GhNvda.Services.Profiles;

namespace GhNvda.App.Screens.Issues;

/// <summary>
/// One issue: its state and metadata, its description, its comments one at a time, and the four writes
/// GitHub allows on it — add a comment, edit one of your own comments, close it, reopen it.
///
/// The shape of every write here is the same, and it is the point of the screen:
///   nothing is sent while a field is being typed, because Enter inside a field adds a line and only a
///   button sends;
///   closing or reopening asks its question first, with the issue number and the repository in it;
///   a success is one Arabic sentence naming what changed and where, and the issue is then re-read so the
///   reader hears what is actually on GitHub;
///   a failure says in Arabic that nothing changed, keeps every character that was typed, and opens the
///   dialog with the classified reason.
///
/// The edit action is offered only on a comment GitHub says the signed-in account wrote, and only when
/// GitHub reported that comment's id. Closing and reopening need push or triage access, which GitHub
/// answers with a permission failure; the screen asks the issue first, so a button that cannot work is
/// disabled with the reason in the hint rather than failing after a question.
/// </summary>
public partial class IssueDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly IssueDetailParameter _issue;
    private readonly PagingState<SubIssueSummary> _subIssues = new();
    private IssueDetail? _detail;
    private bool _busy;
    private bool _subIssuesAvailable;
    private int? _editingIndex;

    /// <summary>Creates the screen for one issue.</summary>
    public IssueDetailView(ScreenContext context, IssueDetailParameter issue)
    {
        _context = context;
        _issue = issue;

        InitializeComponent();

        HeadingText.Text = Ar.Issue.View.Title;
        BodyHeading.Text = Ar.Issue.View.Body.Title;
        CommentsHeading.Text = Ar.Issue.View.Comments.Title;
        NewCommentHeading.Text = Ar.Issue.View.Comment.New;
        EditTitle.Text = Ar.Issue.View.Comment.Title;
        EditHint.Text = Ar.Issue.View.Comment.EditHint;

        AutomationProperties.SetName(MetadataPane, Ar.Issue.Detail.Metadata);
        AutomationProperties.SetName(BodyPane, Ar.Issue.View.Body.Title);
        AutomationProperties.SetName(CommentList, Ar.Issue.View.Comments.Title);
        AutomationProperties.SetName(CommentBodyPane, Ar.Issue.Detail.Comment.Body);
        AutomationProperties.SetName(NewCommentBox, Ar.Issue.View.Comment.New);
        AutomationProperties.SetHelpText(NewCommentBox, Ar.Issue.View.Comment.Hint);
        AutomationProperties.SetName(EditCommentBox, Ar.Issue.View.Comment.EditField);
        AutomationProperties.SetHelpText(EditCommentBox, Ar.Issue.View.Comment.EditHint);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        // The author is the user this screen shows, so this is where it links to a profile. It stays
        // disabled until an issue has loaded, because it acts on the issue's author.
        AuthorProfileButton.Content = Ar.Issue.View.Action.Author;
        AutomationProperties.SetName(AuthorProfileButton, Ar.Issue.View.Action.Author);
        AuthorProfileButton.IsEnabled = false;
        AuthorProfileButton.Click += (_, _) => OpenAuthorProfile();

        EditCommentButton.Content = Ar.Issue.View.Comment.Edit;
        AutomationProperties.SetName(EditCommentButton, Ar.Issue.View.Comment.Edit);

        SaveEditButton.Content = Ar.Issue.View.Comment.Save;
        AutomationProperties.SetName(SaveEditButton, Ar.Issue.View.Comment.Save);

        CancelEditButton.Content = Ar.Issue.View.Comment.Cancel;
        AutomationProperties.SetName(CancelEditButton, Ar.Issue.View.Comment.Cancel);

        SendCommentButton.Content = Ar.Issue.View.Comment.Send;
        AutomationProperties.SetName(SendCommentButton, Ar.Issue.View.Comment.Send);

        EditIssueButton.Content = Ar.Issue.Edit.Open;
        AutomationProperties.SetName(EditIssueButton, Ar.Issue.Edit.Open);
        AutomationProperties.SetHelpText(EditIssueButton, Ar.Issue.Edit.Hint.Form);

        SubIssuesHeading.Text = Ar.Issue.Sub.Title;
        AutomationProperties.SetName(SubIssueList, Ar.Issue.Sub.Title);
        AutomationProperties.SetHelpText(SubIssueList, Ar.Issue.Sub.Hint);

        AddSubIssueButton.Content = Ar.Issue.Sub.Add;
        AutomationProperties.SetName(AddSubIssueButton, Ar.Issue.Sub.Add);

        RemoveSubIssueButton.Content = Ar.Issue.Sub.Remove;
        AutomationProperties.SetName(RemoveSubIssueButton, Ar.Issue.Sub.Remove);

        MoreSubIssuesButton.Content = Ar.Issue.Sub.More;
        AutomationProperties.SetName(MoreSubIssuesButton, Ar.Issue.Sub.More);
        MoreSubIssuesButton.Visibility = Visibility.Collapsed;

        SubIssuesHint.Text = Ar.Issue.Sub.Hint;

        HintText.Text = Ar.Issue.View.Hint.Write + Environment.NewLine + Ar.Issue.View.Hint.EditOwn;

        EditIssueButton.Click += (_, _) => OpenEdit();
        AddSubIssueButton.Click += (_, _) => _ = AddSubIssueAsync();
        RemoveSubIssueButton.Click += (_, _) => _ = RemoveSubIssueAsync();
        MoreSubIssuesButton.Click += (_, _) => _ = LoadSubIssuesAsync(reset: false, CancellationToken.None);
        SubIssueList.SelectionChanged += (_, _) => UpdateSubIssueButtons();

        CommentList.SelectionChanged += OnCommentSelected;
        EditCommentButton.Click += (_, _) => BeginEdit();
        SaveEditButton.Click += (_, _) => _ = SaveEditAsync();
        CancelEditButton.Click += (_, _) => CancelEdit();
        SendCommentButton.Click += (_, _) => _ = SendCommentAsync();
        StateButton.Click += (_, _) => _ = ToggleStateAsync();

        // Until the issue has been read there is nothing to write on, so every write control starts out
        // disabled and the first successful read turns them on.
        SetWritesEnabled();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.IssueDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Issue.View.Title;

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
        if (_context.IsDemoSession)
        {
            // A demo shell has no token, so every request would fail. The screen says there is no account
            // instead of offering writes that cannot work.
            ShowDemoState();
            return Task.CompletedTask;
        }

        return ReloadAsync(ct, announce: true, selectComment: null, clear: true);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        switch (elementId)
        {
            case "meta":
                return MetadataPane.Focus();

            case "body":
                return BodyPane.Focus();

            case "newComment":
                return NewCommentBox.Focus();

            case "subIssues":
                return SubIssueList.Focus();
        }

        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("comment:", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(elementId["comment:".Length..], out var index))
        {
            return false;
        }

        if (_detail is null || index < 0 || index >= _detail.Comments.Count)
        {
            return false;
        }

        CommentList.SelectedIndex = index;
        CommentList.ScrollIntoView(CommentList.Items[index]);
        CommentList.UpdateLayout();

        if (CommentList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
        {
            return item.Focus();
        }

        return CommentList.Focus();
    }

    /// <summary>
    /// Re-reads the issue. Returns null when the read worked, and the Arabic sentence of what went wrong
    /// when it did not, so a caller that has just written something can keep the success sentence and the
    /// read failure side by side instead of letting one hide the other.
    /// </summary>
    private async Task<string?> ReloadAsync(CancellationToken ct, bool announce, int? selectComment, bool clear)
    {
        if (clear)
        {
            MetadataPane.SetReadableText(Ar.Issue.View.Loading);
            AuthorProfileButton.IsEnabled = false;
            BodyPane.SetReadableText(string.Empty);
            CommentList.Items.Clear();
            CommentBodyPane.SetReadableText(string.Empty);
        }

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
                ShowNotFound();
                return Ar.Issue.View.Error.NotFound;
            }

            Fill(detail, selectComment);
            await LoadSubIssuesAsync(reset: true, ct).ConfigureAwait(true);

            if (announce)
            {
                AnnounceLoaded(detail);
            }

            return null;
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
            return Ar.Issue.View.Error.NotFound;
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
            return Ar.Error.NotImplemented.Body;
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            return message;
        }
        catch (OperationCanceledException)
        {
            MetadataPane.SetReadableText(Ar.Device.Cancelled);
            ShowStatus(Ar.Device.Cancelled);
            return Ar.Device.Cancelled;
        }
    }

    private void Fill(IssueDetail detail, int? selectComment)
    {
        var previous = CommentList.SelectedIndex;
        _detail = detail;

        HeadingText.Text = detail.Title;
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, IssueText.MetadataLines(detail)));
        AuthorProfileButton.IsEnabled = !string.IsNullOrWhiteSpace(detail.AuthorLogin);
        BodyPane.SetReadableText(string.IsNullOrWhiteSpace(detail.Body) ? Ar.Issue.View.Body.Empty : detail.Body!);

        CommentList.Items.Clear();
        for (var index = 0; index < detail.Comments.Count; index++)
        {
            CommentList.Items.Add(new CommentRow(IssueText.DescribeComment(index + 1, detail.Comments[index]), detail.Comments[index]));
        }

        if (detail.Comments.Count == 0)
        {
            CommentList.Visibility = Visibility.Collapsed;
            CommentBodyPane.SetReadableText(Ar.Issue.View.Comments.Empty);
        }
        else
        {
            CommentList.Visibility = Visibility.Visible;

            // Coming back from a write keeps the reader on the comment that changed, and a refresh keeps
            // the comment the reader was on instead of jumping to the first one.
            var wanted = selectComment ?? (previous >= 0 ? previous : 0);
            CommentList.SelectedIndex = Math.Clamp(wanted, 0, detail.Comments.Count - 1);
        }

        UpdateHints();
        SetWritesEnabled();
    }

    private void AnnounceLoaded(IssueDetail detail)
    {
        var announcement = detail.Comments.Count == 0
            ? Strings.Format(Ar.Issue.Detail.Loaded, Bidi.Isolate(NumberText.Format(detail.Number)))
            : Strings.Format(
                Ar.Issue.Detail.LoadedComments,
                Bidi.Isolate(NumberText.Format(detail.Number)),
                NumberText.Format(detail.Comments.Count));

        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(announcement, AnnouncementPriority.Polite));
    }

    private void ShowNotFound()
    {
        _detail = null;
        AuthorProfileButton.IsEnabled = false;
        CommentList.Items.Clear();
        CommentList.Visibility = Visibility.Collapsed;
        CommentBodyPane.SetReadableText(string.Empty);
        BodyPane.SetReadableText(string.Empty);
        MetadataPane.SetReadableText(Ar.Issue.View.Error.NotFound);
        ShowStatus(Ar.Issue.View.Error.NotFound);
        SetWritesEnabled();
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.Issue.View.Error.NotFound, AnnouncementPriority.Assertive));
    }

    /// <summary>Opens the profile of the account that opened this issue.</summary>
    private void OpenAuthorProfile()
    {
        if (_detail is null || string.IsNullOrWhiteSpace(_detail.AuthorLogin))
        {
            return;
        }

        var login = _detail.AuthorLogin;
        var entry = new NavigationEntry(
            ScreenIds.Profile,
            ShellRegionId.List,
            ProfileText.Heading(login),
            new ProfileParameter(login));

        _ = _context.Navigate(entry);
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.Issue.Compose.Demo);
        ShowStatus(Ar.Issue.Compose.Demo);
        HintText.Text = Ar.Issue.Compose.Demo;
        SetWritesEnabled();
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.Issue.Compose.Demo, AnnouncementPriority.Polite));
    }

    private void OnCommentSelected(object sender, SelectionChangedEventArgs e)
    {
        if (CommentList.SelectedItem is not CommentRow row)
        {
            EditCommentButton.Visibility = Visibility.Collapsed;
            return;
        }

        CommentBodyPane.SetReadableText(row.Comment.Body);
        UpdateEditButton();

        _context.RecordFocus(IssueText.CommentFocusId(CommentList.SelectedIndex));
    }

    /// <summary>
    /// Editing is offered only where GitHub says the account wrote the comment and reported its id, so the
    /// action never appears on somebody else's words. It is also hidden while a write is in flight.
    /// </summary>
    private void UpdateEditButton()
    {
        var editable = !_busy
            && CommentList.SelectedItem is CommentRow row
            && row.Comment.ViewerDidAuthor
            && row.Comment.Id > 0;

        EditCommentButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Opens the edit fields with the comment's current text in them. Nothing is sent: the reader edits
    /// the text and then chooses save, or cancels and the comment is left as it was.
    /// </summary>
    private void BeginEdit()
    {
        if (_busy || _detail is null || CommentList.SelectedIndex < 0 || CommentList.SelectedIndex >= _detail.Comments.Count)
        {
            return;
        }

        var index = CommentList.SelectedIndex;
        var comment = _detail.Comments[index];

        if (!comment.ViewerDidAuthor || comment.Id <= 0)
        {
            return;
        }

        _editingIndex = index;
        EditCommentBox.Text = comment.Body;
        EditPanel.Visibility = Visibility.Visible;
        EditCommentBox.Focus();
        EditCommentBox.CaretIndex = 0;
        ShowStatus(Ar.Issue.View.Comment.EditHint);
    }

    private void CancelEdit()
    {
        _editingIndex = null;
        EditCommentBox.Text = string.Empty;
        EditPanel.Visibility = Visibility.Collapsed;
        EditCommentButton.Focus();
        ShowStatus(Ar.Issue.View.Comment.Hint);
    }

    private async Task SaveEditAsync()
    {
        if (_busy || _detail is null || _editingIndex is not { } index)
        {
            return;
        }

        if (index < 0 || index >= _detail.Comments.Count)
        {
            CancelEdit();
            return;
        }

        var comment = _detail.Comments[index];
        var body = EditCommentBox.Text;

        if (string.IsNullOrWhiteSpace(body))
        {
            // Nothing is sent: a comment cannot become empty.
            ShowStatus(Ar.Issue.Write.NoEdit);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Write.NoEdit, AnnouncementPriority.Assertive));
            EditCommentBox.Focus();
            return;
        }

        var sentence = IssueText.CommentUpdated(_detail.Number, _issue.FullName);

        var saved = await WriteAsync(
            IssueOperations.CommentEdit,
            token => _context.Issues.UpdateCommentAsync(_issue.Owner, _issue.Name, comment.Id, body, token),
            () => sentence,
            IssueText.CommentUpdateFailed,
            index).ConfigureAwait(true);

        if (saved)
        {
            _editingIndex = null;
            EditCommentBox.Text = string.Empty;
            EditPanel.Visibility = Visibility.Collapsed;
        }
    }

    private async Task SendCommentAsync()
    {
        if (_busy || _detail is null)
        {
            return;
        }

        var body = NewCommentBox.Text;

        if (string.IsNullOrWhiteSpace(body))
        {
            // Nothing is sent: an empty comment is not a comment.
            ShowStatus(Ar.Issue.Write.NoComment);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Write.NoComment, AnnouncementPriority.Assertive));
            NewCommentBox.Focus();
            return;
        }

        var number = _detail.Number;
        var appended = _detail.Comments.Count;
        var sentence = IssueText.CommentAdded(number, _issue.FullName);

        var sent = await WriteAsync(
            IssueOperations.Comment,
            token => _context.Issues.AddCommentAsync(_issue.Owner, _issue.Name, number, body, token),
            () => sentence,
            IssueText.CommentFailed,
            appended).ConfigureAwait(true);

        if (sent)
        {
            // Only a comment that GitHub accepted clears the field. A failure keeps every character.
            NewCommentBox.Text = string.Empty;
        }
    }

    private async Task ToggleStateAsync()
    {
        if (_busy || _detail is null || !_detail.ViewerCanUpdate)
        {
            return;
        }

        var closing = _detail.State == IssueState.Open;
        var number = _detail.Number;

        var question = closing
            ? IssueText.ConfirmClose(number, _issue.FullName)
            : IssueText.ConfirmReopen(number, _issue.FullName);

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            closing ? Ar.Issue.Write.ConfirmClose : Ar.Issue.Write.ConfirmReopen,
            question,
            closing ? Ar.Issue.View.Action.Close : Ar.Issue.View.Action.Reopen);

        if (!confirmed)
        {
            StateButton.Focus();
            return;
        }

        var target = closing ? IssueState.Closed : IssueState.Open;
        var sentence = closing
            ? IssueText.Closed(number, _issue.FullName)
            : IssueText.Reopened(number, _issue.FullName);

        await WriteAsync(
            IssueOperations.State,
            token => _context.Issues.SetIssueStateAsync(_issue.Owner, _issue.Name, number, target, token),
            () => sentence,
            closing ? IssueText.CloseFailed : IssueText.ReopenFailed,
            CommentList.SelectedIndex >= 0 ? CommentList.SelectedIndex : null).ConfigureAwait(true);
    }

    /// <summary>
    /// Runs one write and reports it the same way every time: the success sentence and a re-read of the
    /// issue on success, and a sentence that says nothing changed plus the dialog on failure. The typed
    /// text is never touched here, so a failure leaves the reader where they were with their words intact.
    /// </summary>
    private async Task<bool> WriteAsync(
        string operation,
        Func<CancellationToken, Task> write,
        Func<string> success,
        Func<GitHubError, string> failure,
        int? selectComment)
    {
        if (_busy)
        {
            return false;
        }

        _busy = true;
        SetWritesEnabled();
        ShowStatus(Ar.Issue.Write.Sending);

        try
        {
            await _context.Runner.RunAsync(operation, write, CancellationToken.None).ConfigureAwait(true);

            var sentence = success();
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(sentence, AnnouncementPriority.Assertive));

            var reloadProblem = await ReloadAsync(CancellationToken.None, announce: false, selectComment, clear: false).ConfigureAwait(true);

            // The write is done either way. When the re-read failed as well, both facts stay on the status
            // line: the change happened, and the screen could not show it.
            ShowStatus(reloadProblem is null ? sentence : sentence + Environment.NewLine + reloadProblem);
            return true;
        }
        catch (GitHubException failureError)
        {
            var message = failure(failureError.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failureError.Error);
            return false;
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
            return false;
        }
        finally
        {
            _busy = false;
            SetWritesEnabled();
        }
    }

    /// <summary>The close or reopen button follows the issue's state and what GitHub allows this account.</summary>
    private void ApplyStateButton()
    {
        if (_detail is null)
        {
            StateButton.Content = Ar.Issue.View.Action.Close;
            AutomationProperties.SetName(StateButton, Ar.Issue.View.Action.Close);
            StateButton.IsEnabled = false;
            return;
        }

        var label = _detail.State == IssueState.Open ? Ar.Issue.View.Action.Close : Ar.Issue.View.Action.Reopen;
        StateButton.Content = label;
        AutomationProperties.SetName(StateButton, label);
        StateButton.IsEnabled = _detail.ViewerCanUpdate && !_busy;
    }

    private void UpdateHints()
    {
        HintText.Text = _detail is { ViewerCanUpdate: false }
            ? Ar.Issue.View.CannotUpdate + Environment.NewLine + Ar.Issue.View.Hint.EditOwn
            : Ar.Issue.View.Hint.Write + Environment.NewLine + Ar.Issue.View.Hint.EditOwn;
    }

    /// <summary>
    /// The write controls are usable exactly when an issue is loaded and no write is running. A screen
    /// that could not read its issue, or that is in the demo session, offers no field that would fail.
    /// </summary>
    private void SetWritesEnabled()
    {
        var enabled = !_busy && _detail is not null;

        NewCommentBox.IsEnabled = enabled;
        SendCommentButton.IsEnabled = enabled;
        EditCommentBox.IsEnabled = enabled;
        SaveEditButton.IsEnabled = enabled;
        CancelEditButton.IsEnabled = enabled;
        EditCommentButton.IsEnabled = enabled;
        EditIssueButton.IsEnabled = enabled && _detail is { ViewerCanUpdate: true };
        ApplyStateButton();
        UpdateEditButton();
        UpdateSubIssueButtons();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = ReloadAsync(
                CancellationToken.None,
                announce: true,
                selectComment: CommentList.SelectedIndex >= 0 ? CommentList.SelectedIndex : null,
                clear: true);
        }
    }

    /// <summary>
    /// Opens the issue's edit screen. Editing is offered only where GitHub says this account may change the
    /// issue, so the button never leads to a form that would fail on save.
    /// </summary>
    private void OpenEdit()
    {
        if (_detail is null || !_detail.ViewerCanUpdate)
        {
            return;
        }

        var entry = new NavigationEntry(
            ScreenIds.IssueEdit,
            ShellRegionId.Detail,
            Ar.Issue.Edit.Title,
            new IssueEditParameter(_issue.Owner, _issue.Name, _detail.Number));

        _ = _context.Navigate(entry);
    }

    /// <summary>
    /// Reads one page of the issue's sub-issues. A repository without the feature, or an account without
    /// permission to see it, answers 404 or 403: the section then says so and offers no action, instead of
    /// showing an empty list that looks like "no sub-issues".
    /// </summary>
    private async Task LoadSubIssuesAsync(bool reset, CancellationToken ct)
    {
        if (_detail is null)
        {
            return;
        }

        if (reset)
        {
            _subIssues.Reset();
            SubIssueList.Items.Clear();
        }

        try
        {
            var request = reset || _subIssues.NextCursor is null
                ? PagedRequest.First
                : new PagedRequest(PagedRequest.First.PageSize, _subIssues.NextCursor);

            var page = await _context.Runner
                .RunAsync(
                    IssueOperations.Detail,
                    token => _context.Issues.GetSubIssuesAsync(_issue.Owner, _issue.Name, _detail!.Number, request, token),
                    ct)
                .ConfigureAwait(true);

            _subIssuesAvailable = true;
            _subIssues.Append(page);

            foreach (var subIssue in page.Items)
            {
                SubIssueList.Items.Add(new SubIssueRow(subIssue));
            }

            if (_subIssues.Items.Count == 0)
            {
                SubIssuesHint.Text = Ar.Issue.Sub.Empty;
            }

            MoreSubIssuesButton.Visibility = _subIssues.HasMore ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (GitHubException failure) when (failure.Error.Kind is GitHubErrorKind.NotFound or GitHubErrorKind.Permission)
        {
            _subIssuesAvailable = false;
            _subIssues.Reset();
            SubIssueList.Items.Clear();
            MoreSubIssuesButton.Visibility = Visibility.Collapsed;
            SubIssuesHint.Text = Ar.Issue.Sub.Unavailable;
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            _subIssuesAvailable = false;
            SubIssuesHint.Text = Ar.Error.NotImplemented.Body;
        }
        catch (GitHubException failure)
        {
            _subIssuesAvailable = false;
            SubIssuesHint.Text = ErrorText.Body(failure.Error);
        }
        catch (OperationCanceledException)
        {
            SubIssuesHint.Text = Ar.Device.Cancelled;
        }
        finally
        {
            UpdateSubIssueButtons();
        }
    }

    private void UpdateSubIssueButtons()
    {
        var canWrite = !_busy && _detail is { ViewerCanUpdate: true } && _subIssuesAvailable;

        AddSubIssueButton.IsEnabled = canWrite;
        RemoveSubIssueButton.IsEnabled = canWrite && SubIssueList.SelectedItem is SubIssueRow;
    }

    /// <summary>
    /// Adds one existing issue as a sub-issue, after asking for its number and confirming the change. The
    /// number is the only thing the reader types; the id GitHub's endpoint takes is looked up by the
    /// service, so nothing here builds an id from a pattern.
    /// </summary>
    private async Task AddSubIssueAsync()
    {
        if (_busy || _detail is null || !_detail.ViewerCanUpdate || !_subIssuesAvailable)
        {
            return;
        }

        var answer = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Sub.Add,
            Ar.Issue.Sub.NumberPrompt,
            string.Empty);

        if (answer is null)
        {
            AddSubIssueButton.Focus();
            return;
        }

        if (!int.TryParse(answer.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var subIssueNumber)
            || subIssueNumber <= 0)
        {
            ShowStatus(Ar.Issue.Sub.InvalidNumber);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Sub.InvalidNumber, AnnouncementPriority.Assertive));
            AddSubIssueButton.Focus();
            return;
        }

        if (subIssueNumber == _detail.Number)
        {
            ShowStatus(Ar.Issue.Sub.Self);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Issue.Sub.Self, AnnouncementPriority.Assertive));
            AddSubIssueButton.Focus();
            return;
        }

        var parentNumber = _detail.Number;

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Sub.ConfirmAdd,
            IssueEditText.ConfirmAdd(subIssueNumber, parentNumber, _issue.FullName),
            Ar.Issue.Sub.Add);

        if (!confirmed)
        {
            AddSubIssueButton.Focus();
            return;
        }

        await WriteSubIssueAsync(
            token => _context.Issues.AddSubIssueAsync(_issue.Owner, _issue.Name, parentNumber, subIssueNumber, token),
            IssueEditText.SubIssueAdded(subIssueNumber, parentNumber, _issue.FullName),
            IssueEditText.SubIssueAddFailed).ConfigureAwait(true);
    }

    /// <summary>Removes the selected sub-issue from this issue, after a question that names both numbers.</summary>
    private async Task RemoveSubIssueAsync()
    {
        if (_busy || _detail is null || !_detail.ViewerCanUpdate || !_subIssuesAvailable)
        {
            return;
        }

        if (SubIssueList.SelectedItem is not SubIssueRow row)
        {
            return;
        }

        var parentNumber = _detail.Number;
        var subIssueNumber = row.SubIssue.Number;

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Issue.Sub.ConfirmRemove,
            IssueEditText.ConfirmRemove(subIssueNumber, parentNumber, _issue.FullName),
            Ar.Issue.Sub.Remove);

        if (!confirmed)
        {
            RemoveSubIssueButton.Focus();
            return;
        }

        await WriteSubIssueAsync(
            token => _context.Issues.RemoveSubIssueAsync(_issue.Owner, _issue.Name, parentNumber, subIssueNumber, token),
            IssueEditText.SubIssueRemoved(subIssueNumber, parentNumber, _issue.FullName),
            IssueEditText.SubIssueRemoveFailed).ConfigureAwait(true);
    }

    /// <summary>
    /// Runs one sub-issue write the same way the other writes run: the sentence, then a re-read of the
    /// list so what is on screen is what GitHub holds; a failure says nothing changed and shows the reason.
    /// </summary>
    private async Task WriteSubIssueAsync(
        Func<CancellationToken, Task> write,
        string success,
        Func<GitHubError, string> failure)
    {
        _busy = true;
        SetWritesEnabled();
        ShowStatus(Ar.Issue.Write.Sending);

        try
        {
            await _context.Runner.RunAsync(IssueOperations.SubIssue, write, CancellationToken.None).ConfigureAwait(true);
            _context.Logger.Info(IssueOperations.SubIssue, LogMessages.SubIssueChanged, success);

            await LoadSubIssuesAsync(reset: true, CancellationToken.None).ConfigureAwait(true);
            ShowStatus(success);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(success, AnnouncementPriority.Assertive));
        }
        catch (GitHubException failureError)
        {
            var message = failure(failureError.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failureError.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _busy = false;
            SetWritesEnabled();
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One sub-issue row: its number, title and state as the accessible name, its state shown below.</summary>
    private sealed class SubIssueRow
    {
        public SubIssueRow(SubIssueSummary subIssue)
        {
            SubIssue = subIssue;
            Spoken = IssueEditText.DescribeSubIssue(subIssue);
            Title = Bidi.Isolate(NumberText.Format(subIssue.Number) + " · " + subIssue.Title);
            Metadata = IssueText.StateName(subIssue.State, null);
            Badges = Array.Empty<string>();
        }

        public SubIssueSummary SubIssue { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => Spoken;
    }

    /// <summary>One comment row: its header as the accessible name, its body shown in the pane below.</summary>
    private sealed class CommentRow
    {
        private readonly string _header;

        public CommentRow(string header, IssueComment comment)
        {
            _header = header;
            Comment = comment;

            Title = Bidi.Isolate(comment.AuthorLogin);
            Metadata = Bidi.Isolate(DateText.Format(comment.CreatedAt));
            Badges = Array.Empty<string>();
            Spoken = header;
        }

        public IssueComment Comment { get; }

        public string Title { get; }

        public string Metadata { get; }

        public IReadOnlyList<string> Badges { get; }

        public string Spoken { get; }

        public override string ToString() => _header;
    }
}
