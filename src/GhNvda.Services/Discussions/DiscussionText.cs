using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Discussions;

/// <summary>
/// Every Arabic sentence a discussion screen shows, built in one place so it can be tested without a
/// window and so the list, the thread and the announcements never word the same fact differently.
/// Nothing here invents a field: each line is made from a value GitHub reports and a catalog key that
/// exists for it.
/// </summary>
public static class DiscussionText
{
    /// <summary>The accessible name of one discussion row.</summary>
    public static string DescribeRow(DiscussionSummary discussion)
    {
        ArgumentNullException.ThrowIfNull(discussion);

        return Strings.Format(
            Ar.Discussion.List.Item.A11y,
            Bidi.Isolate(NumberText.Format(discussion.Number)),
            Bidi.Isolate(discussion.Title),
            Bidi.Isolate(discussion.CategoryName),
            Bidi.Isolate(discussion.AuthorLogin),
            CommentCount(discussion.CommentCount),
            Strings.Format(Ar.Discussion.List.Item.Updated, Bidi.Isolate(DateText.Format(discussion.UpdatedAt))));
    }

    /// <summary>The line that names the repository a discussion belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Discussion.List.Repository, Bidi.Isolate(fullName));

    /// <summary>The category a discussion belongs to, as its own line.</summary>
    public static string CategoryLine(string categoryName) =>
        Strings.Format(Ar.Common.Label.Line, Ar.Discussion.View.Category.Label, Bidi.Isolate(categoryName));

    /// <summary>The count of comments as a short Arabic phrase, including the "no comments" case.</summary>
    public static string CommentCount(int count) => count <= 0
        ? Ar.Discussion.List.Comments.None
        : Strings.Format(Ar.Discussion.List.Comments.Count, NumberText.Format(count));

    /// <summary>The state of one discussion in words: answered or not, and locked or not.</summary>
    public static string StateName(bool isAnswered, bool locked)
    {
        if (locked)
        {
            return isAnswered ? Ar.Discussion.View.State.LockedAnswered : Ar.Discussion.View.State.Locked;
        }

        return isAnswered ? Ar.Discussion.View.State.Answered : Ar.Discussion.View.State.Open;
    }

    /// <summary>
    /// The badges a row carries: the category it belongs to, its state, and whether it is locked. All three
    /// are words, so nothing about a discussion is carried by a colour.
    /// </summary>
    public static IReadOnlyList<string> Badges(DiscussionSummary discussion)
    {
        ArgumentNullException.ThrowIfNull(discussion);

        var badges = new List<string>();

        if (!string.IsNullOrWhiteSpace(discussion.CategoryName))
        {
            badges.Add(discussion.CategoryName);
        }

        badges.Add(StateName(discussion.IsAnswered, discussion.Locked));
        return badges;
    }

    /// <summary>
    /// The metadata block of the detail screen: the category, the state, who started it and when, when it
    /// last changed, and how many comments the thread holds. One line per fact, so a reader can step
    /// through them.
    /// </summary>
    public static IReadOnlyList<string> MetadataLines(DiscussionDetail discussion)
    {
        ArgumentNullException.ThrowIfNull(discussion);

        return new List<string>
        {
            CategoryLine(discussion.CategoryName),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Discussion.View.State.Label,
                StateName(discussion.IsAnswered, discussion.Locked)),
            Strings.Format(
                Ar.Discussion.View.OpenedBy,
                Bidi.Isolate(discussion.AuthorLogin),
                Bidi.Isolate(DateText.Format(discussion.CreatedAt))),
            Strings.Format(Ar.Discussion.View.Updated, Bidi.Isolate(DateText.Format(discussion.UpdatedAt))),
            Strings.Format(Ar.Common.Label.Line, Ar.Discussion.View.Comments.Title, CommentCount(discussion.TotalCommentCount)),
        };
    }

    /// <summary>
    /// The accessible name of one comment row: where it sits in the thread, who wrote it and when, whether
    /// it is the chosen answer, and which comment it answers when it is a reply.
    /// </summary>
    public static string DescribeComment(int oneBasedIndex, DiscussionCommentItem comment)
    {
        ArgumentNullException.ThrowIfNull(comment);

        var sentence = comment.ReplyToId is { Length: > 0 }
            ? Strings.Format(
                Ar.Discussion.View.Comment.ReplyA11y,
                Bidi.Isolate(NumberText.Format(oneBasedIndex)),
                Bidi.Isolate(comment.ReplyToAuthor ?? Ar.Common.Unknown),
                Bidi.Isolate(comment.AuthorLogin),
                Bidi.Isolate(DateText.Format(comment.CreatedAt)))
            : Strings.Format(
                Ar.Discussion.View.Comment.A11y,
                Bidi.Isolate(NumberText.Format(oneBasedIndex)),
                Bidi.Isolate(comment.AuthorLogin),
                Bidi.Isolate(DateText.Format(comment.CreatedAt)));

        if (comment.IsAnswer)
        {
            sentence = sentence + " · " + Ar.Discussion.View.Comment.Answer;
        }

        if (comment.HiddenReplies > 0)
        {
            sentence = sentence + " · " + Strings.Format(
                Ar.Discussion.View.Comment.HiddenReplies,
                NumberText.Format(comment.HiddenReplies));
        }

        return sentence;
    }

    /// <summary>The element id a screen restores focus to for this discussion.</summary>
    public static string FocusId(int number) => "discussion:" + NumberText.Format(number);

    /// <summary>The element id a screen restores focus to for one comment.</summary>
    public static string CommentFocusId(int zeroBasedIndex) => "discussionComment:" + NumberText.Format(zeroBasedIndex);

    /// <summary>The one sentence spoken after a discussion was created: what exists and where, with its number.</summary>
    public static string Created(int number, string repositoryFullName) =>
        Strings.Format(Ar.Discussion.Write.Created, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after a comment was added to a discussion.</summary>
    public static string CommentAdded(int number, string repositoryFullName) =>
        Strings.Format(Ar.Discussion.Write.CommentAdded, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>The sentence spoken after a reply was added to one comment of a discussion.</summary>
    public static string ReplyAdded(int number, string repositoryFullName) =>
        Strings.Format(Ar.Discussion.Write.ReplyAdded, Bidi.Isolate(NumberText.Format(number)), Bidi.Isolate(repositoryFullName));

    /// <summary>What a failed creation says: first that nothing was created, then the classified reason.</summary>
    public static string CreateFailed(GitHubError error) => Failure(Ar.Discussion.Write.ErrorCreate, error);

    /// <summary>What a failed comment says: the comment was not added, and why.</summary>
    public static string CommentFailed(GitHubError error) => Failure(Ar.Discussion.Write.ErrorComment, error);

    /// <summary>
    /// One failure sentence for a write. A failure GitHub answered says what did not happen. A failure that
    /// never produced an answer cannot say that: the request may have reached GitHub and been applied, so
    /// the sentence says the outcome is unconfirmed and points at the thread to check before trying again.
    /// </summary>
    private static string Failure(string notDoneTemplate, GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var template = Unconfirmed(error) ? Ar.Discussion.Write.Unconfirmed : notDoneTemplate;

        return Strings.Format(template, ErrorText.Body(error));
    }

    /// <summary>
    /// True for the failures where GitHub never said what happened: a transport failure, or a reply the app
    /// could not read. Every other kind is an answer, and an answer that did not apply the write.
    /// </summary>
    private static bool Unconfirmed(GitHubError error) =>
        error.Kind is GitHubErrorKind.Network or GitHubErrorKind.Unknown or GitHubErrorKind.Canceled;

    /// <summary>
    /// The question the confirmation step reads out before a discussion is created: the repository, the
    /// category and the title, one per line, so the reader hears exactly what will be sent.
    /// </summary>
    public static string ConfirmCreate(NewDiscussionDraft draft, string repositoryFullName, string categoryName)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return Strings.Format(
            Ar.Discussion.Write.ConfirmCreateBody,
            Bidi.Isolate(repositoryFullName),
            Bidi.Isolate(categoryName),
            Bidi.Isolate(draft.Title.Trim()));
    }

    /// <summary>The question the confirmation step reads out before a reply is posted.</summary>
    public static string ConfirmReply(string replyToAuthor, int number, string repositoryFullName) =>
        Strings.Format(
            Ar.Discussion.Write.ConfirmReplyBody,
            Bidi.Isolate(string.IsNullOrWhiteSpace(replyToAuthor) ? Ar.Common.Unknown : replyToAuthor),
            Bidi.Isolate(NumberText.Format(number)),
            Bidi.Isolate(repositoryFullName));

    /// <summary>Joins values with the Arabic comma the catalog defines, never a Latin one.</summary>
    public static string Join(IReadOnlyList<string> values) =>
        string.Join(Ar.Common.List.Separator + " ", values);
}
