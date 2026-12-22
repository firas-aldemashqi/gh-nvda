using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// Issues read through GraphQL, one page at a time, plus one issue with its comments.
///
/// Field names from GitHub's schema:
///   Repository.issues(first, after, states, orderBy) -> IssueConnection
///   https://docs.github.com/en/graphql/reference/objects#repository
///   Issue.number, .title, .state, .stateReason, .author, .createdAt, .updatedAt, .body, .labels,
///   .assignees, .milestone, .comments
///   https://docs.github.com/en/graphql/reference/objects#issue
///   IssueState is exactly OPEN or CLOSED
///   https://docs.github.com/en/graphql/reference/enums#issuestate
///   IssueStateReason is COMPLETED, NOT_PLANNED or REOPENED
///   https://docs.github.com/en/graphql/reference/enums#issuestatereason
///   IssueOrderField has CREATED_AT, UPDATED_AT and COMMENTS
///   https://docs.github.com/en/graphql/reference/enums#issueorderfield
/// </summary>
public sealed class GitHubIssueService : IIssueService
{
    private const int MaxPageSize = 100;

    /// <summary>How many comments one request asks for; GitHub's ceiling for a connection.</summary>
    private const int CommentPageSize = 100;

    /// <summary>
    /// The most comment pages one issue will fetch. Ten pages is a thousand comments, which is far past
    /// any thread this screen is for; past it the description and the first thousand comments are shown
    /// rather than a request that never ends.
    /// </summary>
    private const int MaxCommentPages = 10;

    private const string OrderFieldToken = "__ORDER_FIELD__";

    private const string OrderDirectionToken = "__ORDER_DIRECTION__";

    private const string IssuesQuery = @"
query RepositoryIssues($owner: String!, $name: String!, $first: Int!, $after: String, $states: [IssueState!]) {
  repository(owner: $owner, name: $name) {
    issues(
      first: $first
      after: $after
      states: $states
      orderBy: { field: __ORDER_FIELD__, direction: __ORDER_DIRECTION__ }
    ) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {
        number
        title
        state
        author { login }
        updatedAt
        labels(first: 10) { nodes { name } }
        comments { totalCount }
      }
    }
  }
}";

    private const string IssueDetailQuery = @"
query RepositoryIssue($owner: String!, $name: String!, $number: Int!, $first: Int!) {
  repository(owner: $owner, name: $name) {
    issue(number: $number) {
      number
      title
      state
      stateReason
      author { login }
      createdAt
      updatedAt
      body
      labels(first: 10) { nodes { name } }
      assignees(first: 10) { nodes { login } }
      milestone { title }
      comments(first: $first) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes { author { login } createdAt body }
      }
    }
  }
}";

    private const string IssueCommentsQuery = @"
query RepositoryIssueComments($owner: String!, $name: String!, $number: Int!, $first: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    issue(number: $number) {
      comments(first: $first, after: $after) {
        pageInfo { hasNextPage endCursor }
        nodes { author { login } createdAt body }
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubIssueService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<IssueSummary>> GetIssuesAsync(
        string owner,
        string name,
        IssueQuery query,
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
            ["states"] = query.State is null ? null : new[] { query.State == IssueState.Open ? "OPEN" : "CLOSED" },
        };

        // The order is an enum on this side and one of three documented field names on GitHub's, so it is
        // substituted into the document rather than sent as a string variable: nothing a user types
        // reaches it.
        var document = IssuesQuery
            .Replace(OrderFieldToken, OrderField(query.Sort), StringComparison.Ordinal)
            .Replace(OrderDirectionToken, OrderDirection(query.Sort), StringComparison.Ordinal);

        var data = await _client.QueryAsync<RepositoryIssuesData>(document, variables, ct).ConfigureAwait(false);
        var connection = data.Repository?.Issues;

        if (connection is null)
        {
            // No repository means no issues this account can see, which the screen shows as an empty
            // list rather than as a failure.
            return PagedResult<IssueSummary>.Empty;
        }

        var items = new List<IssueSummary>();

        foreach (var node in connection.Nodes ?? new List<IssueNode>())
        {
            items.Add(ToSummary(node));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<IssueSummary>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<IssueDetail?> GetIssueAsync(string owner, string name, int number, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["number"] = number,
            ["first"] = CommentPageSize,
        };

        var data = await _client.QueryAsync<RepositoryIssueData>(IssueDetailQuery, variables, ct).ConfigureAwait(false);
        var issue = data.Repository?.Issue;

        if (issue is null)
        {
            // No repository, or no issue under that number this account can see: the screen says so
            // instead of showing an empty issue.
            return null;
        }

        var comments = new List<IssueComment>();
        AppendComments(comments, issue.Comments?.Nodes);

        var after = issue.Comments?.PageInfo is { HasNextPage: true } ? issue.Comments.PageInfo.EndCursor : null;
        var pages = 1;

        while (after is not null && pages < MaxCommentPages)
        {
            var next = new Dictionary<string, object?>
            {
                ["owner"] = owner,
                ["name"] = name,
                ["number"] = number,
                ["first"] = CommentPageSize,
                ["after"] = after,
            };

            var more = await _client.QueryAsync<RepositoryIssueCommentsData>(IssueCommentsQuery, next, ct).ConfigureAwait(false);
            var connection = more.Repository?.Issue?.Comments;

            if (connection is null)
            {
                break;
            }

            AppendComments(comments, connection.Nodes);
            after = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;
            pages++;
        }

        return new IssueDetail(
            owner + "/" + name,
            issue.Number,
            issue.Title ?? string.Empty,
            string.Equals(issue.State, "CLOSED", StringComparison.OrdinalIgnoreCase) ? IssueState.Closed : IssueState.Open,
            StateReason(issue.StateReason),
            issue.Author?.Login ?? string.Empty,
            issue.CreatedAt,
            issue.UpdatedAt,
            Names(issue.Labels?.Nodes),
            Logins(issue.Assignees?.Nodes),
            issue.Milestone?.Title,
            issue.Body,
            comments);
    }

    private static void AppendComments(List<IssueComment> comments, List<CommentNode>? nodes)
    {
        foreach (var node in nodes ?? new List<CommentNode>())
        {
            comments.Add(new IssueComment(node.Author?.Login ?? string.Empty, node.CreatedAt, node.Body ?? string.Empty));
        }
    }

    private static string OrderField(IssueSort sort) => sort switch
    {
        IssueSort.Newest => "CREATED_AT",
        IssueSort.Oldest => "CREATED_AT",
        IssueSort.MostCommented => "COMMENTS",
        _ => "UPDATED_AT",
    };

    private static string OrderDirection(IssueSort sort) => sort switch
    {
        IssueSort.Oldest => "ASC",
        _ => "DESC",
    };

    private static IssueStateReason? StateReason(string? reason) => reason switch
    {
        "COMPLETED" => IssueStateReason.Completed,
        "NOT_PLANNED" => IssueStateReason.NotPlanned,
        "REOPENED" => IssueStateReason.Reopened,
        _ => null,
    };

    private static List<string> Names(List<LabelNode>? nodes)
    {
        var names = new List<string>();

        foreach (var node in nodes ?? new List<LabelNode>())
        {
            if (!string.IsNullOrEmpty(node.Name))
            {
                names.Add(node.Name!);
            }
        }

        return names;
    }

    private static List<string> Logins(List<AssigneeNode>? nodes)
    {
        var logins = new List<string>();

        foreach (var node in nodes ?? new List<AssigneeNode>())
        {
            if (!string.IsNullOrEmpty(node.Login))
            {
                logins.Add(node.Login!);
            }
        }

        return logins;
    }

    private static IssueSummary ToSummary(IssueNode node)
    {
        return new IssueSummary(
            node.Number,
            node.Title ?? string.Empty,
            string.Equals(node.State, "CLOSED", StringComparison.OrdinalIgnoreCase) ? IssueState.Closed : IssueState.Open,
            node.Author?.Login ?? string.Empty,
            node.UpdatedAt,
            Names(node.Labels?.Nodes),
            node.Comments?.TotalCount ?? 0);
    }

    /// <summary>data.repository.</summary>
    internal sealed class RepositoryIssuesData
    {
        public IssueRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository.issues.</summary>
    internal sealed class IssueRepositoryNode
    {
        public IssueConnection? Issues { get; set; }
    }

    /// <summary>The issue connection: totalCount, pageInfo and nodes.</summary>
    internal sealed class IssueConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<IssueNode>? Nodes { get; set; }
    }

    /// <summary>One issue node, as the list reads it.</summary>
    internal sealed class IssueNode
    {
        public int Number { get; set; }

        public string? Title { get; set; }

        public string? State { get; set; }

        public ActorNode? Author { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public LabelConnection? Labels { get; set; }

        public CommentsConnection? Comments { get; set; }
    }

    /// <summary>Issue.author, read only for its login.</summary>
    internal sealed class ActorNode
    {
        public string? Login { get; set; }
    }

    /// <summary>Issue.labels.</summary>
    internal sealed class LabelConnection
    {
        public List<LabelNode>? Nodes { get; set; }
    }

    /// <summary>One label.</summary>
    internal sealed class LabelNode
    {
        public string? Name { get; set; }
    }

    /// <summary>Issue.comments, read only for its count.</summary>
    internal sealed class CommentsConnection
    {
        public int TotalCount { get; set; }
    }

    /// <summary>One page cursor pair.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }

    /// <summary>data.repository, for the one-issue query.</summary>
    internal sealed class RepositoryIssueData
    {
        public IssueDetailRepository? Repository { get; set; }
    }

    /// <summary>data.repository.issue, for the one-issue query.</summary>
    internal sealed class IssueDetailRepository
    {
        public IssueDetailNode? Issue { get; set; }
    }

    /// <summary>One issue with everything the detail screen shows.</summary>
    internal sealed class IssueDetailNode
    {
        public int Number { get; set; }

        public string? Title { get; set; }

        public string? State { get; set; }

        public string? StateReason { get; set; }

        public ActorNode? Author { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public string? Body { get; set; }

        public LabelConnection? Labels { get; set; }

        public AssigneeConnection? Assignees { get; set; }

        public MilestoneNode? Milestone { get; set; }

        public IssueCommentConnection? Comments { get; set; }
    }

    /// <summary>Issue.assignees.</summary>
    internal sealed class AssigneeConnection
    {
        public List<AssigneeNode>? Nodes { get; set; }
    }

    /// <summary>One assignee, read only for the login.</summary>
    internal sealed class AssigneeNode
    {
        public string? Login { get; set; }
    }

    /// <summary>Issue.milestone, read only for its title.</summary>
    internal sealed class MilestoneNode
    {
        public string? Title { get; set; }
    }

    /// <summary>Issue.comments with its page of nodes.</summary>
    internal sealed class IssueCommentConnection
    {
        public PageInfoNode? PageInfo { get; set; }

        public List<CommentNode>? Nodes { get; set; }
    }

    /// <summary>One comment: its author, its time and its body.</summary>
    internal sealed class CommentNode
    {
        public ActorNode? Author { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public string? Body { get; set; }
    }

    /// <summary>data.repository, for the comments-only query.</summary>
    internal sealed class RepositoryIssueCommentsData
    {
        public CommentsOnlyRepository? Repository { get; set; }
    }

    /// <summary>data.repository.issue, for the comments-only query.</summary>
    internal sealed class CommentsOnlyRepository
    {
        public CommentsOnlyIssue? Issue { get; set; }
    }

    /// <summary>The issue the comments-only query hangs off.</summary>
    internal sealed class CommentsOnlyIssue
    {
        public IssueCommentConnection? Comments { get; set; }
    }
}
