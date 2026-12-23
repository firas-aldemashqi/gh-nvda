using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Issues;
using GhNvda.Services.Profiles;

namespace GhNvda.App.Screens.Issues;

/// <summary>
/// One issue: its state and metadata, its description, and its comments one at a time so a long thread
/// is read a comment at a time instead of as one wall of text. Read-only on purpose: this wave opens no
/// write on GitHub, so nothing here pretends to be a button that closes or comments.
/// </summary>
public partial class IssueDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly IssueDetailParameter _issue;
    private IssueDetail? _detail;

    /// <summary>Creates the screen for one issue.</summary>
    public IssueDetailView(ScreenContext context, IssueDetailParameter issue)
    {
        _context = context;
        _issue = issue;

        InitializeComponent();

        HeadingText.Text = Ar.Issue.View.Title;
        BodyHeading.Text = Ar.Issue.View.Body.Title;
        CommentsHeading.Text = Ar.Issue.View.Comments.Title;
        HintText.Text = Ar.Issue.Detail.Hint.Read;

        AutomationProperties.SetName(MetadataPane, Ar.Issue.Detail.Metadata);
        AutomationProperties.SetName(BodyPane, Ar.Issue.View.Body.Title);
        AutomationProperties.SetName(CommentList, Ar.Issue.View.Comments.Title);
        AutomationProperties.SetName(CommentBodyPane, Ar.Issue.Detail.Comment.Body);

        // The author is the user this screen shows, so this is where it links to a profile. It stays
        // disabled until an issue has loaded, because it acts on the issue's author.
        AuthorProfileButton.Content = Ar.Issue.View.Action.Author;
        AutomationProperties.SetName(AuthorProfileButton, Ar.Issue.View.Action.Author);
        AuthorProfileButton.IsEnabled = false;
        AuthorProfileButton.Click += (_, _) => OpenAuthorProfile();

        CommentList.SelectionChanged += OnCommentSelected;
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
    public Task LoadAsync(CancellationToken ct) => ReloadAsync(ct);

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        switch (elementId)
        {
            case "meta":
                return MetadataPane.Focus();

            case "body":
                return BodyPane.Focus();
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

    private async Task ReloadAsync(CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Issue.View.Loading);
        AuthorProfileButton.IsEnabled = false;
        BodyPane.SetReadableText(string.Empty);
        CommentList.Items.Clear();
        CommentBodyPane.SetReadableText(string.Empty);

        try
        {
            var detail = await _context.Runner
                .RunAsync(
                    LogOperations.IssueDetail,
                    token => _context.Issues.GetIssueAsync(_issue.Owner, _issue.Name, _issue.Number, token),
                    ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowNotFound();
                return;
            }

            Fill(detail);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            MetadataPane.SetReadableText(Ar.Device.Cancelled);
        }
    }

    private void Fill(IssueDetail detail)
    {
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
            CommentList.SelectedIndex = 0;
        }

        var announcement = detail.Comments.Count == 0
            ? Strings.Format(Ar.Issue.Detail.Loaded, detail.Number)
            : Strings.Format(Ar.Issue.Detail.LoadedComments, detail.Number, detail.Comments.Count);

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

    private void OnCommentSelected(object sender, SelectionChangedEventArgs e)
    {
        if (CommentList.SelectedItem is not CommentRow row)
        {
            return;
        }

        CommentBodyPane.SetReadableText(row.Comment.Body);
        _context.RecordFocus(IssueText.CommentFocusId(CommentList.SelectedIndex));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = ReloadAsync(CancellationToken.None);
        }
    }

    /// <summary>One comment row: its header as the accessible name, its body shown in the pane below.</summary>
    /// <summary>
    /// One comment as a row: the author as the title, when it was written as the metadata, and the whole
    /// sentence the reader hears. The body itself is in the pane under the list, so the row stays short.
    /// </summary>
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
