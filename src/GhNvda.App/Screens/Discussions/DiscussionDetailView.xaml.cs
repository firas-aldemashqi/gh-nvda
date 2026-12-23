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
using GhNvda.Services.Discussions;
using GhNvda.Services.Profiles;

namespace GhNvda.App.Screens.Discussions;

/// <summary>
/// One discussion: its category and state, its text, its thread one comment at a time, and the two writes
/// GitHub allows on it, a comment and a reply to a selected comment.
///
/// The shape of both writes is the same, and it is the point of the screen:
///   nothing is sent while a field is being typed, because Enter inside a field adds a line and only a
///   button sends;
///   a reply asks its question first, naming the comment it answers and the person who wrote it;
///   a success is one Arabic sentence naming what changed and where, and the discussion is then re-read so
///   the reader hears what is actually on GitHub;
///   a failure says in Arabic that nothing changed, keeps every character that was typed, and opens the
///   dialog with the classified reason.
///
/// A locked discussion is read-only here: GitHub refuses a comment on one, so the two write controls are
/// disabled and the hint says why instead of failing after a question.
/// </summary>
public partial class DiscussionDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly DiscussionDetailParameter _discussion;
    private DiscussionDetail? _detail;
    private bool _busy;

    /// <summary>Creates the screen for one discussion.</summary>
    public DiscussionDetailView(ScreenContext context, DiscussionDetailParameter discussion)
    {
        _context = context;
        _discussion = discussion;

        InitializeComponent();

        BodyHeading.Text = Ar.Discussion.View.Body.Title;
        CommentsHeading.Text = Ar.Discussion.View.Comments.Title;
        NewCommentHeading.Text = Ar.Discussion.View.Comment.New;

        AutomationProperties.SetName(MetadataPane, Ar.Discussion.View.Metadata);
        AutomationProperties.SetName(BodyPane, Ar.Discussion.View.Body.Title);
        AutomationProperties.SetName(CommentList, Ar.Discussion.View.Comments.Title);
        AutomationProperties.SetName(CommentBodyPane, Ar.Discussion.View.Comment.Body);
        AutomationProperties.SetName(NewCommentBox, Ar.Discussion.View.Comment.New);
        AutomationProperties.SetHelpText(NewCommentBox, Ar.Discussion.View.Comment.Hint);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        AuthorProfileButton.Content = Ar.Discussion.View.Action.Author;
        AutomationProperties.SetName(AuthorProfileButton, Ar.Discussion.View.Action.Author);
        AuthorProfileButton.IsEnabled = false;
        AuthorProfileButton.Click += (_, _) => OpenAuthorProfile();

        ReplyButton.Content = Ar.Discussion.View.Comment.Reply;
        AutomationProperties.SetName(ReplyButton, Ar.Discussion.View.Comment.Reply);
        AutomationProperties.SetHelpText(ReplyButton, Ar.Discussion.View.Comment.ReplyHint);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        SendCommentButton.Content = Ar.Discussion.View.Comment.Send;
        AutomationProperties.SetName(SendCommentButton, Ar.Discussion.View.Comment.Send);

        HintText.Text = Ar.Discussion.View.Hint.Write;

        CommentList.SelectionChanged += OnCommentSelected;
        SendCommentButton.Click += (_, _) => _ = SendCommentAsync();
        ReplyButton.Click += (_, _) => _ = ReplyAsync();
        RefreshButton.Click += (_, _) => _ = ReloadAsync(CancellationToken.None, announce: true, selectComment: null, clear: true);

        SetWritesEnabled();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.DiscussionDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Discussion.View.Title;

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
        }

        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("discussionComment:", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(elementId["discussionComment:".Length..], out var index))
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
    /// Re-reads the discussion. Returns null when the read worked, and the Arabic sentence of what went wrong
    /// when it did not, so a caller that has just written something can keep the success sentence and the
    /// read failure side by side instead of letting one hide the other.
    /// </summary>
    private async Task<string?> ReloadAsync(CancellationToken ct, bool announce, int? selectComment, bool clear)
    {
        if (clear)
        {
            MetadataPane.SetReadableText(Ar.Discussion.View.Loading);
            AuthorProfileButton.IsEnabled = false;
            BodyPane.SetReadableText(string.Empty);
            CommentList.Items.Clear();
            CommentBodyPane.SetReadableText(string.Empty);
        }

        try
        {
            var detail = await _context.Runner
                .RunAsync(
                    DiscussionOperations.Detail,
                    token => _context.Discussions.GetDiscussionAsync(_discussion.Owner, _discussion.Name, _discussion.Number, token),
                    ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowNotFound();
                return Ar.Discussion.View.Error.NotFound;
            }

            Fill(detail, selectComment);

            if (announce)
            {
                AnnounceLoaded(detail);
            }

            return null;
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
            return Ar.Discussion.View.Error.NotFound;
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            Announce(Ar.Error.NotImplemented.Body);
            return Ar.Error.NotImplemented.Body;
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnounceAssertive(message);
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

    private void Fill(DiscussionDetail detail, int? selectComment)
    {
        var previous = CommentList.SelectedIndex;
        _detail = detail;

        HeadingText.Text = Bidi.Isolate("#" + NumberText.Format(detail.Number)) + " " + Bidi.Isolate(detail.Title);
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, DiscussionText.MetadataLines(detail)));
        AuthorProfileButton.IsEnabled = !string.IsNullOrWhiteSpace(detail.AuthorLogin);
        BodyPane.SetReadableText(string.IsNullOrWhiteSpace(detail.Body) ? Ar.Discussion.View.Body.Empty : detail.Body!);

        CommentList.Items.Clear();

        for (var index = 0; index < detail.Comments.Count; index++)
        {
            var comment = detail.Comments[index];
            CommentList.Items.Add(new CommentRow(
                DiscussionText.DescribeComment(index + 1, comment),
                DiscussionText.DescribeComment(index + 1, comment),
                comment.Body,
                comment));
        }

        if (detail.Comments.Count == 0)
        {
            CommentList.Visibility = Visibility.Collapsed;
            CommentBodyPane.SetReadableText(Ar.Discussion.View.Comments.Empty);
        }
        else
        {
            CommentList.Visibility = Visibility.Visible;

            // Coming back from a write keeps the reader on the comment that changed, and a refresh keeps the
            // comment the reader was on instead of jumping to the first one.
            var wanted = selectComment ?? (previous >= 0 ? previous : 0);
            CommentList.SelectedIndex = Math.Clamp(wanted, 0, detail.Comments.Count - 1);
        }

        SetWritesEnabled();
    }

    private void AnnounceLoaded(DiscussionDetail detail)
    {
        var announcement = detail.TotalCommentCount == 0
            ? Strings.Format(Ar.Discussion.View.Loaded, Bidi.Isolate(NumberText.Format(detail.Number)))
            : Strings.Format(
                Ar.Discussion.View.LoadedComments,
                Bidi.Isolate(NumberText.Format(detail.Number)),
                NumberText.Format(detail.TotalCommentCount));

        Announce(announcement);
    }

    private void ShowNotFound()
    {
        _detail = null;
        AuthorProfileButton.IsEnabled = false;
        CommentList.Items.Clear();
        CommentList.Visibility = Visibility.Collapsed;
        CommentBodyPane.SetReadableText(string.Empty);
        BodyPane.SetReadableText(string.Empty);
        MetadataPane.SetReadableText(Ar.Discussion.View.Error.NotFound);
        ShowStatus(Ar.Discussion.View.Error.NotFound);
        SetWritesEnabled();
        AnnounceAssertive(Ar.Discussion.View.Error.NotFound);
    }

    /// <summary>Opens the profile of the account that started this discussion.</summary>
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
        MetadataPane.SetReadableText(Ar.Discussion.View.Demo);
        ShowStatus(Ar.Discussion.View.Demo);
        HintText.Text = Ar.Discussion.View.Demo;
        SetWritesEnabled();
        Announce(Ar.Discussion.View.Demo);
    }

    private void OnCommentSelected(object sender, SelectionChangedEventArgs e)
    {
        if (CommentList.SelectedItem is not CommentRow row)
        {
            CommentBodyPane.SetReadableText(string.Empty);
            UpdateWriteButtons();
            return;
        }

        CommentBodyPane.SetReadableText(row.Body);
        UpdateWriteButtons();

        _context.RecordFocus(DiscussionText.CommentFocusId(CommentList.SelectedIndex));
    }

    /// <summary>
    /// Both write controls follow one rule: no write while one is in flight, no write on a locked discussion,
    /// and a reply only when a comment is selected. Nothing here decides what the comment says.
    /// </summary>
    private void UpdateWriteButtons()
    {
        var writable = !_busy && _detail is { Locked: false };

        SendCommentButton.IsEnabled = writable;
        ReplyButton.IsEnabled = writable && CommentList.SelectedItem is CommentRow;
    }

    private async Task SendCommentAsync()
    {
        if (_busy || _detail is null || _detail.Locked)
        {
            return;
        }

        var body = NewCommentBox.Text;

        if (string.IsNullOrWhiteSpace(body))
        {
            // Nothing is sent: an empty comment is not a comment.
            ShowStatus(Ar.Discussion.Write.NoComment);
            AnnounceAssertive(Ar.Discussion.Write.NoComment);
            NewCommentBox.Focus();
            return;
        }

        var number = _detail.Number;
        var sentence = DiscussionText.CommentAdded(number, _discussion.FullName);

        var sent = await WriteAsync(
            () => _context.Discussions.AddCommentAsync(_detail!.Id, body, null, CancellationToken.None),
            sentence,
            DiscussionText.CommentFailed,
            _detail.Comments.Count).ConfigureAwait(true);

        if (sent)
        {
            // Only a comment GitHub accepted clears the field. A failure keeps every character.
            NewCommentBox.Text = string.Empty;
        }
    }

    private async Task ReplyAsync()
    {
        if (_busy || _detail is null || _detail.Locked)
        {
            return;
        }

        if (CommentList.SelectedItem is not CommentRow row || string.IsNullOrEmpty(row.Comment.Id))
        {
            ShowStatus(Ar.Discussion.View.Comment.ReplyHint);
            Announce(Ar.Discussion.View.Comment.ReplyHint);
            return;
        }

        var body = NewCommentBox.Text;

        if (string.IsNullOrWhiteSpace(body))
        {
            ShowStatus(Ar.Discussion.Write.NoComment);
            AnnounceAssertive(Ar.Discussion.Write.NoComment);
            NewCommentBox.Focus();
            return;
        }

        var number = _detail.Number;
        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Discussion.Write.ConfirmReply,
            DiscussionText.ConfirmReply(row.Comment.ReplyToAuthor ?? row.Comment.AuthorLogin, number, _discussion.FullName),
            Ar.Discussion.View.Comment.Reply);

        if (!confirmed)
        {
            ReplyButton.Focus();
            return;
        }

        var replyTo = row.Comment.Id;
        var sentence = DiscussionText.ReplyAdded(number, _discussion.FullName);

        var sent = await WriteAsync(
            () => _context.Discussions.AddCommentAsync(_detail!.Id, body, replyTo, CancellationToken.None),
            sentence,
            DiscussionText.CommentFailed,
            CommentList.SelectedIndex).ConfigureAwait(true);

        if (sent)
        {
            NewCommentBox.Text = string.Empty;
        }
    }

    /// <summary>
    /// Runs one write and reports it the same way every time: the success sentence and a re-read of the
    /// discussion on success, and a sentence that says nothing changed plus the dialog on failure. The typed
    /// text is never touched here, so a failure leaves the reader where they were with their words intact.
    /// </summary>
    private async Task<bool> WriteAsync(
        Func<Task> write,
        string sentence,
        Func<GitHubError, string> failure,
        int? selectComment)
    {
        if (_busy)
        {
            return false;
        }

        _busy = true;
        SetWritesEnabled();
        ShowStatus(Ar.Discussion.Write.Sending);

        try
        {
            await _context.Runner
                .RunAsync(DiscussionOperations.Comment, _ => write(), CancellationToken.None)
                .ConfigureAwait(true);

            AnnounceAssertive(sentence);

            var reloadProblem = await ReloadAsync(CancellationToken.None, announce: false, selectComment, clear: false)
                .ConfigureAwait(true);

            // The write is done either way. When the re-read failed as well, both facts stay on the status
            // line: the change happened, and the screen could not show it.
            ShowStatus(reloadProblem is null ? sentence : sentence + Environment.NewLine + reloadProblem);
            return true;
        }
        catch (GitHubException failureError)
        {
            var message = failure(failureError.Error);
            ShowStatus(message);
            AnnounceAssertive(message);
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

    private void SetWritesEnabled()
    {
        UpdateWriteButtons();
        RefreshButton.IsEnabled = !_busy;
        AuthorProfileButton.IsEnabled = !_busy && _detail is { AuthorLogin.Length: > 0 };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = ReloadAsync(CancellationToken.None, announce: true, selectComment: null, clear: true);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void AnnounceAssertive(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Assertive));

    /// <summary>One comment row: the sentence a reader hears, and the body the pane shows when it is chosen.</summary>
    private sealed class CommentRow
    {
        public CommentRow(string title, string spoken, string body, DiscussionCommentItem comment)
        {
            Title = title;
            Spoken = spoken;
            Body = body;
            Comment = comment;
        }

        public string Title { get; }

        public string Spoken { get; }

        public string Body { get; }

        public DiscussionCommentItem Comment { get; }

        /// <summary>The metadata line is empty: everything a row says is in its title sentence.</summary>
        public string Metadata => string.Empty;

        /// <summary>The badges a comment row carries: none, because its state is in its sentence.</summary>
        public IReadOnlyList<string> Badges => Array.Empty<string>();
    }
}
