using GhNvda.Contracts.Models;

namespace GhNvda.Services.Discussions;

/// <summary>
/// One discussion category of a repository. GitHub allows up to 25 per repository, and every discussion
/// belongs to exactly one, which is why the list filters by it and the new-discussion form requires it.
/// https://docs.github.com/en/graphql/reference/objects#discussioncategory
/// </summary>
public sealed record DiscussionCategory(
    string Id,
    string Name,
    string Emoji,
    string? Description,
    bool IsAnswerable);

/// <summary>
/// One discussion as the list shows it: the number GitHub gives it inside the repository, its title, the
/// category it belongs to, who started it, when it changed, how many comments it holds, and whether an
/// answer has been chosen.
/// </summary>
public sealed record DiscussionSummary(
    int Number,
    string Title,
    string CategoryName,
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int CommentCount,
    bool IsAnswered,
    bool Locked);

/// <summary>
/// One comment of a discussion, with the two facts a reader needs to follow a thread: whether it is the
/// chosen answer, and which comment it answers when it is a reply.
/// <see cref="Id"/> is GitHub's node id, which is what a reply is addressed to.
/// </summary>
public sealed record DiscussionCommentItem(
    string Id,
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    string Body,
    bool IsAnswer,
    string? ReplyToId,
    string? ReplyToAuthor,
    int HiddenReplies = 0);

/// <summary>
/// One discussion with everything the detail screen shows. The comments are already flattened into one
/// reading order: each top-level comment followed by its replies, so a reader arrows through a thread
/// instead of opening a tree.
/// </summary>
public sealed record DiscussionDetail(
    string RepositoryFullName,
    string Id,
    int Number,
    string Title,
    string CategoryName,
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Body,
    bool IsAnswered,
    bool Locked,
    bool ViewerCanUpdate,
    string Url,
    IReadOnlyList<DiscussionCommentItem> Comments,
    int TotalCommentCount);

/// <summary>
/// How the discussion list is ordered. GitHub's order fields are CREATED_AT and UPDATED_AT; there is no
/// comment-count order on this connection, so the app offers the two it has.
/// https://docs.github.com/en/graphql/reference/input-objects#discussionorderfield
/// </summary>
public enum DiscussionSort
{
    /// <summary>Most recently updated first. The default, because it is what a reader usually wants.</summary>
    RecentlyUpdated,

    /// <summary>Newest first.</summary>
    Newest,
}

/// <summary>
/// What a caller asks the discussion list for: one category or all of them, an order, and which page.
/// A null <see cref="CategoryId"/> means every category, which is GitHub's own default.
/// </summary>
public sealed record DiscussionQuery(
    DiscussionSort Sort = DiscussionSort.RecentlyUpdated,
    string? CategoryId = null,
    PagedRequest? Page = null)
{
    /// <summary>The first page of every category, most recently updated first.</summary>
    public static DiscussionQuery First { get; } = new();

    /// <summary>The page request, defaulting to the first page when the caller left it out.</summary>
    public PagedRequest Request => Page ?? PagedRequest.First;
}

/// <summary>
/// A discussion about to be created: the category it belongs to, its title and its body. GitHub requires
/// all three, and the app refuses a draft that is missing one before any request leaves the machine.
/// </summary>
public sealed record NewDiscussionDraft(string CategoryId, string Title, string Body)
{
    /// <summary>True when no category was chosen, which GitHub rejects.</summary>
    public bool IsMissingCategory => string.IsNullOrWhiteSpace(CategoryId);

    /// <summary>True when the title is blank, which GitHub rejects.</summary>
    public bool IsMissingTitle => string.IsNullOrWhiteSpace(Title);

    /// <summary>True when the body is blank, which GitHub rejects.</summary>
    public bool IsMissingBody => string.IsNullOrWhiteSpace(Body);
}

/// <summary>What GitHub answered after a discussion was created: the number it gave it, and its address.</summary>
public sealed record CreatedDiscussion(int Number, string Url);

/// <summary>What GitHub answered after a comment was added: its node id, which a reply is addressed to, and its address.</summary>
public sealed record CreatedDiscussionComment(string Id, string Url);
