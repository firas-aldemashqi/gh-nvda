using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Discussions;

/// <summary>
/// Discussions through GitHub's GraphQL API, which is the only surface GitHub documents for them:
///   Repository.discussionCategories(first) -> DiscussionCategoryConnection
///   Repository.discussions(first, after, categoryId, orderBy) -> DiscussionConnection
///   Repository.discussion(number) -> Discussion
///   createDiscussion(input: CreateDiscussionInput!)
///   addDiscussionComment(input: AddDiscussionCommentInput!)
/// https://docs.github.com/en/graphql/guides/using-the-graphql-api-for-discussions
/// https://docs.github.com/en/graphql/reference/discussions
///
/// Two facts from those pages shape this file:
///   a discussion's thread is one level deep: a comment has replies and a reply has a parent, so the
///   thread is flattened here, in order, rather than shown as a tree a reader would have to expand;
///   a comment is addressed by its node id, never by its position, so a reply names the id of the comment
///   it answers.
/// </summary>
public sealed class GitHubDiscussionService : IDiscussionService
{
    /// <summary>How many rows one request asks for; GitHub's ceiling for a connection.</summary>
    private const int MaxPageSize = 100;

    /// <summary>How many replies one comment's own connection is asked for.</summary>
    private const int ReplyPageSize = 20;

    /// <summary>
    /// How many comment pages one discussion will read. Ten pages is a thousand comments, far past any
    /// thread this screen is for; past it the first thousand are shown and the count says how many exist.
    /// </summary>
    private const int MaxCommentPages = 10;

    private const string OrderFieldToken = "__ORDER_FIELD__";

    private const string CategoriesQuery = @"
query RepositoryDiscussionCategories($owner: String!, $name: String!, $first: Int!) {
  repository(owner: $owner, name: $name) {
    discussionCategories(first: $first) {
      nodes { id name emoji description isAnswerable }
    }
  }
}";

    private const string DiscussionsQuery = @"
query RepositoryDiscussions($owner: String!, $name: String!, $first: Int!, $after: String, $categoryId: ID) {
  repository(owner: $owner, name: $name) {
    discussions(
      first: $first
      after: $after
      categoryId: $categoryId
      orderBy: { field: __ORDER_FIELD__, direction: DESC }
    ) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {
        number
        title
        category { name }
        author { login }
        createdAt
        updatedAt
        isAnswered
        locked
        comments { totalCount }
      }
    }
  }
}";

    private const string DiscussionDetailQuery = @"
query RepositoryDiscussion($owner: String!, $name: String!, $number: Int!, $first: Int!, $replyFirst: Int!) {
  repository(owner: $owner, name: $name) {
    discussion(number: $number) {
      id
      number
      title
      body
      url
      createdAt
      updatedAt
      isAnswered
      locked
      viewerCanUpdate
      category { name }
      author { login }
      comments(first: $first) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes {
          id
          body
          createdAt
          isAnswer
          viewerDidAuthor
          author { login }
          replyTo { id author { login } }
          replies(first: $replyFirst) {
            totalCount
            nodes {
              id
              body
              createdAt
              isAnswer
              viewerDidAuthor
              author { login }
              replyTo { id author { login } }
            }
          }
        }
      }
    }
  }
}";

    private const string DiscussionCommentsQuery = @"
query RepositoryDiscussionComments($owner: String!, $name: String!, $number: Int!, $first: Int!, $after: String, $replyFirst: Int!) {
  repository(owner: $owner, name: $name) {
    discussion(number: $number) {
      comments(first: $first, after: $after) {
        pageInfo { hasNextPage endCursor }
        nodes {
          id
          body
          createdAt
          isAnswer
          viewerDidAuthor
          author { login }
          replyTo { id author { login } }
          replies(first: $replyFirst) {
            totalCount
            nodes {
              id
              body
              createdAt
              isAnswer
              viewerDidAuthor
              author { login }
              replyTo { id author { login } }
            }
          }
        }
      }
    }
  }
}";

    /// <summary>
    /// The repository's node id, which the create mutation needs and a discussion never reports.
    /// https://docs.github.com/en/graphql/reference/input-objects#creatediscussioninput
    /// </summary>
    private const string RepositoryIdQuery = @"
query RepositoryIdentity($owner: String!, $name: String!) {
  repository(owner: $owner, name: $name) {
    id
  }
}";

    private const string CreateDiscussionMutation = @"
mutation CreateDiscussion($input: CreateDiscussionInput!) {
  createDiscussion(input: $input) {
    discussion {
      number
      url
    }
  }
}";

    private const string AddCommentMutation = @"
mutation AddDiscussionComment($input: AddDiscussionCommentInput!) {
  addDiscussionComment(input: $input) {
    comment {
      id
      url
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubDiscussionService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DiscussionCategory>> GetCategoriesAsync(
        string owner,
        string name,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = 25,
        };

        var data = await _client
            .QueryAsync<CategoriesData>(CategoriesQuery, variables, ct)
            .ConfigureAwait(false);

        var categories = new List<DiscussionCategory>();

        foreach (var node in data.Repository?.DiscussionCategories?.Nodes ?? new List<CategoryNode>())
        {
            if (string.IsNullOrEmpty(node.Id) || string.IsNullOrEmpty(node.Name))
            {
                continue;
            }

            categories.Add(new DiscussionCategory(
                node.Id!,
                node.Name!,
                node.Emoji ?? string.Empty,
                node.Description,
                node.IsAnswerable));
        }

        return categories;
    }

    /// <inheritdoc />
    public async Task<PagedResult<DiscussionSummary>> GetDiscussionsAsync(
        string owner,
        string name,
        DiscussionQuery query,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(query);

        var page = query.Request;

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = Math.Clamp(page.PageSize, 1, MaxPageSize),
            ["after"] = page.Cursor,
            ["categoryId"] = string.IsNullOrWhiteSpace(query.CategoryId) ? null : query.CategoryId,
        };

        // The order is an enum here and one of two documented field names on GitHub's, so it is
        // substituted into the document: nothing a user types reaches the query.
        var document = DiscussionsQuery.Replace(
            OrderFieldToken,
            OrderField(query.Sort),
            StringComparison.Ordinal);

        var data = await _client
            .QueryAsync<DiscussionsData>(document, variables, ct)
            .ConfigureAwait(false);

        var connection = data.Repository?.Discussions;

        if (connection is null)
        {
            // No repository means no discussions this account can see, which the screen shows as an
            // empty list rather than as a failure.
            return PagedResult<DiscussionSummary>.Empty;
        }

        var items = new List<DiscussionSummary>();

        foreach (var node in connection.Nodes ?? new List<DiscussionNode>())
        {
            items.Add(new DiscussionSummary(
                node.Number,
                node.Title ?? string.Empty,
                node.Category?.Name ?? string.Empty,
                node.Author?.Login ?? string.Empty,
                node.CreatedAt,
                node.UpdatedAt,
                node.Comments?.TotalCount ?? 0,
                node.IsAnswered ?? false,
                node.Locked));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<DiscussionSummary>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<DiscussionDetail?> GetDiscussionAsync(
        string owner,
        string name,
        int number,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["number"] = number,
            ["first"] = MaxPageSize,
            ["replyFirst"] = ReplyPageSize,
        };

        var data = await _client
            .QueryAsync<DiscussionDetailData>(DiscussionDetailQuery, variables, ct)
            .ConfigureAwait(false);

        var discussion = data.Repository?.Discussion;

        if (discussion is null)
        {
            // No repository, or no discussion under that number this account can see: the screen says so
            // instead of showing an empty discussion.
            return null;
        }

        var comments = new List<DiscussionCommentItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        AppendComments(comments, seen, discussion.Comments?.Nodes);

        var after = discussion.Comments?.PageInfo is { HasNextPage: true }
            ? discussion.Comments.PageInfo.EndCursor
            : null;
        var pages = 1;

        while (after is not null && pages < MaxCommentPages)
        {
            var next = new Dictionary<string, object?>
            {
                ["owner"] = owner,
                ["name"] = name,
                ["number"] = number,
                ["first"] = MaxPageSize,
                ["after"] = after,
                ["replyFirst"] = ReplyPageSize,
            };

            var more = await _client
                .QueryAsync<DiscussionCommentsData>(DiscussionCommentsQuery, next, ct)
                .ConfigureAwait(false);

            var connection = more.Repository?.Discussion?.Comments;

            if (connection is null)
            {
                break;
            }

            AppendComments(comments, seen, connection.Nodes);
            after = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;
            pages++;
        }

        return new DiscussionDetail(
            owner + "/" + name,
            discussion.Id ?? string.Empty,
            discussion.Number,
            discussion.Title ?? string.Empty,
            discussion.Category?.Name ?? string.Empty,
            discussion.Author?.Login ?? string.Empty,
            discussion.CreatedAt,
            discussion.UpdatedAt,
            discussion.Body,
            discussion.IsAnswered ?? false,
            discussion.Locked,
            discussion.ViewerCanUpdate,
            discussion.Url ?? string.Empty,
            comments,
            discussion.Comments?.TotalCount ?? comments.Count);
    }

    /// <inheritdoc />
    public async Task<CreatedDiscussion> CreateDiscussionAsync(
        string owner,
        string name,
        NewDiscussionDraft draft,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.IsMissingCategory || draft.IsMissingTitle || draft.IsMissingBody)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                DiscussionOperations.Create,
                "A discussion needs a category, a title and a body, and GitHub requires all three."));
        }

        // The mutation takes the repository's node id, which no discussion reports, so it is read first.
        // Two round trips for one write is the cost of the documented input shape; the id is not cached,
        // because a wrong cached id would create a discussion in the wrong repository.
        var identity = await _client
            .QueryAsync<RepositoryIdData>(
                RepositoryIdQuery,
                new Dictionary<string, object?> { ["owner"] = owner, ["name"] = name },
                ct)
            .ConfigureAwait(false);

        var repositoryId = identity.Repository?.Id;

        if (string.IsNullOrEmpty(repositoryId))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.NotFound,
                DiscussionOperations.Create,
                "GitHub did not report the repository's node id, so the discussion cannot be created."));
        }

        var input = new Dictionary<string, object?>
        {
            ["repositoryId"] = repositoryId,
            ["categoryId"] = draft.CategoryId,
            ["title"] = draft.Title.Trim(),
            ["body"] = draft.Body,
        };

        var created = await _client
            .QueryAsync<CreateDiscussionData>(
                CreateDiscussionMutation,
                new Dictionary<string, object?> { ["input"] = input },
                ct)
            .ConfigureAwait(false);

        var discussion = created.CreateDiscussion?.Discussion;

        if (discussion is null || discussion.Number <= 0)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                DiscussionOperations.Create,
                "GitHub accepted the request without returning the discussion it created."));
        }

        return new CreatedDiscussion(discussion.Number, discussion.Url ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<CreatedDiscussionComment> AddCommentAsync(
        string discussionId,
        string body,
        string? replyToId,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(discussionId);

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                DiscussionOperations.Comment,
                "The comment body is empty, and GitHub requires one."));
        }

        var input = new Dictionary<string, object?>
        {
            ["discussionId"] = discussionId,
            ["body"] = body,
            ["replyToId"] = string.IsNullOrWhiteSpace(replyToId) ? null : replyToId,
        };

        var created = await _client
            .QueryAsync<AddCommentData>(
                AddCommentMutation,
                new Dictionary<string, object?> { ["input"] = input },
                ct)
            .ConfigureAwait(false);

        var comment = created.AddDiscussionComment?.Comment;

        if (comment is null || string.IsNullOrEmpty(comment.Id))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                DiscussionOperations.Comment,
                "GitHub accepted the request without returning the comment it created."));
        }

        return new CreatedDiscussionComment(comment.Id!, comment.Url ?? string.Empty);
    }

    /// <summary>
    /// Appends one page of comments to the flattened thread: a comment first, then its replies in the
    /// order GitHub returned them. A comment already added is skipped, because a reply GitHub reports both
    /// under its parent and in the thread must not appear twice. A comment whose replies are more than one
    /// request returned carries that count, so the screen can say that the thread is longer than shown
    /// instead of pretending it ended.
    /// </summary>
    private static void AppendComments(
        List<DiscussionCommentItem> comments,
        HashSet<string> seen,
        List<CommentNode>? nodes)
    {
        foreach (var node in nodes ?? new List<CommentNode>())
        {
            if (string.IsNullOrEmpty(node.Id) || !seen.Add(node.Id!))
            {
                continue;
            }

            comments.Add(ToComment(node, hiddenReplies: 0));

            var replies = node.Replies?.Nodes ?? new List<CommentNode>();
            var hidden = node.Replies is null ? 0 : Math.Max(0, node.Replies.TotalCount - replies.Count);

            if (replies.Count == 0 && hidden > 0)
            {
                // Every reply was reported elsewhere, or none of them came back: the count still has to
                // reach the reader, so the comment just added is replaced by one that carries it.
                comments[^1] = ToComment(node, hidden);
            }

            for (var index = 0; index < replies.Count; index++)
            {
                var reply = replies[index];

                if (string.IsNullOrEmpty(reply.Id) || !seen.Add(reply.Id!))
                {
                    continue;
                }

                // The count of replies GitHub did not return belongs to the parent, and it is said once,
                // on the last reply that was shown, so the reader hears it in the thread's own order.
                var hiddenHere = index == replies.Count - 1 ? hidden : 0;
                comments.Add(ToComment(reply, hiddenHere));
            }
        }
    }

    private static DiscussionCommentItem ToComment(CommentNode node, int hiddenReplies) =>
        new(
            node.Id ?? string.Empty,
            node.Author?.Login ?? string.Empty,
            node.CreatedAt,
            node.Body ?? string.Empty,
            node.IsAnswer,
            node.ReplyTo?.Id,
            node.ReplyTo?.Author?.Login,
            hiddenReplies);

    private static string OrderField(DiscussionSort sort) => sort switch
    {
        DiscussionSort.Newest => "CREATED_AT",
        _ => "UPDATED_AT",
    };

    /// <summary>data.repository, for the category list.</summary>
    internal sealed class CategoriesData
    {
        public CategoryRepository? Repository { get; set; }
    }

    /// <summary>data.repository, with the category connection.</summary>
    internal sealed class CategoryRepository
    {
        public CategoryConnection? DiscussionCategories { get; set; }
    }

    /// <summary>Repository.discussionCategories.</summary>
    internal sealed class CategoryConnection
    {
        public List<CategoryNode>? Nodes { get; set; }
    }

    /// <summary>One discussion category.</summary>
    internal sealed class CategoryNode
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public string? Emoji { get; set; }

        public string? Description { get; set; }

        public bool IsAnswerable { get; set; }
    }

    /// <summary>data.repository, for the discussion list.</summary>
    internal sealed class DiscussionsData
    {
        public DiscussionsRepository? Repository { get; set; }
    }

    /// <summary>data.repository, with the discussion connection.</summary>
    internal sealed class DiscussionsRepository
    {
        public DiscussionConnection? Discussions { get; set; }
    }

    /// <summary>Repository.discussions.</summary>
    internal sealed class DiscussionConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<DiscussionNode>? Nodes { get; set; }
    }

    /// <summary>One discussion as the list reads it.</summary>
    internal sealed class DiscussionNode
    {
        public int Number { get; set; }

        public string? Title { get; set; }

        public CategoryNode? Category { get; set; }

        public ActorNode? Author { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        /// <summary>Nullable because the reference describes it as a filter as well as a field.</summary>
        public bool? IsAnswered { get; set; }

        public bool Locked { get; set; }

        public CommentsCount? Comments { get; set; }
    }

    /// <summary>Issue-style author reference, read only for the login.</summary>
    internal sealed class ActorNode
    {
        public string? Login { get; set; }
    }

    /// <summary>A connection read only for its count: the comments of a discussion in the list.</summary>
    internal sealed class CommentsCount
    {
        public int TotalCount { get; set; }
    }

    /// <summary>One page cursor pair.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }

    /// <summary>data.repository, for the one-discussion query.</summary>
    internal sealed class DiscussionDetailData
    {
        public DiscussionDetailRepository? Repository { get; set; }
    }

    /// <summary>data.repository, with the one discussion.</summary>
    internal sealed class DiscussionDetailRepository
    {
        public DiscussionDetailNode? Discussion { get; set; }
    }

    /// <summary>One discussion with everything the detail screen shows.</summary>
    internal sealed class DiscussionDetailNode
    {
        public string? Id { get; set; }

        public int Number { get; set; }

        public string? Title { get; set; }

        public string? Body { get; set; }

        public string? Url { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public bool? IsAnswered { get; set; }

        public bool Locked { get; set; }

        public bool ViewerCanUpdate { get; set; }

        public CategoryNode? Category { get; set; }

        public ActorNode? Author { get; set; }

        public CommentConnection? Comments { get; set; }
    }

    /// <summary>Discussion.comments, with its page and its nodes.</summary>
    internal sealed class CommentConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<CommentNode>? Nodes { get; set; }
    }

    /// <summary>One comment of a thread, with the replies it holds and the comment it answers.</summary>
    internal sealed class CommentNode
    {
        public string? Id { get; set; }

        public string? Body { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public bool IsAnswer { get; set; }

        public bool ViewerDidAuthor { get; set; }

        public ActorNode? Author { get; set; }

        public CommentReference? ReplyTo { get; set; }

        public RepliesConnection? Replies { get; set; }
    }

    /// <summary>DiscussionComment.replyTo, read for the id and the author of the comment answered.</summary>
    internal sealed class CommentReference
    {
        public string? Id { get; set; }

        public ActorNode? Author { get; set; }
    }

    /// <summary>DiscussionComment.replies: how many there are, and the page of them this request asked for.</summary>
    internal sealed class RepliesConnection
    {
        public int TotalCount { get; set; }

        public List<CommentNode>? Nodes { get; set; }
    }

    /// <summary>data.repository, for the comments-only query.</summary>
    internal sealed class DiscussionCommentsData
    {
        public DiscussionCommentsRepository? Repository { get; set; }
    }

    /// <summary>data.repository, with the discussion the comments hang off.</summary>
    internal sealed class DiscussionCommentsRepository
    {
        public CommentsOnlyDiscussion? Discussion { get; set; }
    }

    /// <summary>The discussion the comments-only query hangs off.</summary>
    internal sealed class CommentsOnlyDiscussion
    {
        public CommentConnection? Comments { get; set; }
    }

    /// <summary>data.repository, for the node id the create mutation needs.</summary>
    internal sealed class RepositoryIdData
    {
        public RepositoryIdNode? Repository { get; set; }
    }

    /// <summary>data.repository, read only for its node id.</summary>
    internal sealed class RepositoryIdNode
    {
        public string? Id { get; set; }
    }

    /// <summary>data.createDiscussion.</summary>
    internal sealed class CreateDiscussionData
    {
        public CreateDiscussionPayload? CreateDiscussion { get; set; }
    }

    /// <summary>The mutation's payload: the discussion it created.</summary>
    internal sealed class CreateDiscussionPayload
    {
        public CreatedDiscussionNode? Discussion { get; set; }
    }

    /// <summary>The discussion a create returned, read for its number and its address.</summary>
    internal sealed class CreatedDiscussionNode
    {
        public int Number { get; set; }

        public string? Url { get; set; }
    }

    /// <summary>data.addDiscussionComment.</summary>
    internal sealed class AddCommentData
    {
        public AddCommentPayload? AddDiscussionComment { get; set; }
    }

    /// <summary>The mutation's payload: the comment it created.</summary>
    internal sealed class AddCommentPayload
    {
        public CreatedCommentNode? Comment { get; set; }
    }

    /// <summary>The comment a create returned, read for its node id and its address.</summary>
    internal sealed class CreatedCommentNode
    {
        public string? Id { get; set; }

        public string? Url { get; set; }
    }
}
