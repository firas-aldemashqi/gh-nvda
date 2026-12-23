using System.Net.Http;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// Issues through GitHub: the reads over GraphQL, one page at a time, plus one issue with its comments;
/// the five writes over REST, because GitHub documents a REST endpoint for each of them and a write is
/// never retried.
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
      viewerCanUpdate
      comments(first: $first) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes { databaseId viewerDidAuthor author { login } createdAt body }
      }
    }
  }
}";

    /// <summary>
    /// The two lists the new-issue form needs, in one request. Repository.labels and
    /// Repository.assignableUsers are both documented connections; assignableUsers is the one GitHub
    /// exposes for "accounts that may be assigned an issue here", which is what the form offers.
    /// https://docs.github.com/en/graphql/reference/objects#repository
    /// </summary>
    private const string ComposerOptionsQuery = @"
query RepositoryIssueComposer($owner: String!, $name: String!, $first: Int!) {
  repository(owner: $owner, name: $name) {
    labels(first: $first) { nodes { name } }
    assignableUsers(first: $first) { nodes { login } }
  }
}";

    private const string IssueCommentsQuery = @"
query RepositoryIssueComments($owner: String!, $name: String!, $number: Int!, $first: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    issue(number: $number) {
      comments(first: $first, after: $after) {
        pageInfo { hasNextPage endCursor }
        nodes { databaseId viewerDidAuthor author { login } createdAt body }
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
            comments,
            issue.ViewerCanUpdate);
    }

    /// <inheritdoc />
    public async Task<IssueComposerOptions> GetComposerOptionsAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = MaxPageSize,
        };

        var data = await _client.QueryAsync<ComposerOptionsData>(ComposerOptionsQuery, variables, ct).ConfigureAwait(false);
        var repository = data.Repository;

        if (repository is null)
        {
            // No repository this account can see: the form still opens, with nothing to choose.
            return IssueComposerOptions.Empty;
        }

        return new IssueComposerOptions(
            Names(repository.Labels?.Nodes),
            Logins(repository.AssignableUsers?.Nodes));
    }

    /// <inheritdoc />
    public async Task<CreatedIssue> CreateIssueAsync(string owner, string name, NewIssueDraft draft, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.IsMissingTitle)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                IssueOperations.Create,
                "The draft has no title, and GitHub requires one."));
        }

        var payload = new CreateIssuePayload
        {
            Title = draft.Title.Trim(),
            Body = string.IsNullOrWhiteSpace(draft.Body) ? null : draft.Body,
            Labels = draft.Labels.Count == 0 ? null : draft.Labels.ToArray(),
            Assignees = string.IsNullOrWhiteSpace(draft.Assignee) ? null : new[] { draft.Assignee! },
        };

        var created = await _client
            .SendAsync<RestIssuePayload>(HttpMethod.Post, IssuesPath(owner, name), payload, ct)
            .ConfigureAwait(false);

        if (created is null)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                IssueOperations.Create,
                "GitHub accepted the request without returning the issue it created."));
        }

        return new CreatedIssue(
            created.Number,
            created.HtmlUrl ?? string.Empty,
            RestNames(created.Labels),
            RestLogins(created.Assignees));
    }

    /// <inheritdoc />
    public async Task<CreatedComment> AddCommentAsync(
        string owner,
        string name,
        int number,
        string body,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                IssueOperations.Comment,
                "The comment body is empty, and GitHub requires one."));
        }

        var payload = new CommentPayload { Body = body };

        var created = await _client
            .SendAsync<RestCommentPayload>(HttpMethod.Post, IssueCommentsPath(owner, name, number), payload, ct)
            .ConfigureAwait(false);

        if (created is null)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                IssueOperations.Comment,
                "GitHub accepted the request without returning the comment it created."));
        }

        return new CreatedComment(created.Id, created.HtmlUrl ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task UpdateCommentAsync(
        string owner,
        string name,
        long commentId,
        string body,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(commentId);

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                IssueOperations.CommentEdit,
                "The edited comment body is empty, and GitHub requires one."));
        }

        var payload = new CommentPayload { Body = body };

        await _client
            .SendAsync<RestCommentPayload>(HttpMethod.Patch, IssueCommentPath(owner, name, commentId), payload, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetIssueStateAsync(
        string owner,
        string name,
        int number,
        IssueState state,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var payload = new IssueStatePayload
        {
            State = state == IssueState.Closed ? "closed" : "open",
        };

        await _client
            .SendAsync<RestIssuePayload>(HttpMethod.Patch, IssuePath(owner, name, number), payload, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UpdatedIssue> UpdateIssueAsync(
        string owner,
        string name,
        int number,
        IssueEditDraft draft,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.IsMissingTitle)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                IssueOperations.Edit,
                "The draft has no title, and GitHub requires one."));
        }

        // Every field the form owns is sent, not only the ones that changed: the reader confirms the whole
        // form, so the whole form is what is applied. An empty description is sent as an empty string,
        // which is the documented way to clear it, and an empty array removes every label or assignee.
        var payload = new UpdateIssuePayload
        {
            Title = draft.Title.Trim(),
            Body = draft.Body ?? string.Empty,
            Labels = draft.Labels.ToArray(),
            Assignees = draft.Assignees.ToArray(),
        };

        var updated = await _client
            .SendAsync<RestIssuePayload>(HttpMethod.Patch, IssuePath(owner, name, number), payload, ct)
            .ConfigureAwait(false);

        if (updated is null)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                IssueOperations.Edit,
                "GitHub accepted the request without returning the issue it updated."));
        }

        return new UpdatedIssue(
            updated.Number == 0 ? number : updated.Number,
            updated.HtmlUrl ?? string.Empty,
            updated.Title ?? draft.Title.Trim(),
            RestNames(updated.Labels),
            RestLogins(updated.Assignees));
    }

    /// <inheritdoc />
    public async Task<PagedResult<SubIssueSummary>> GetSubIssuesAsync(
        string owner,
        string name,
        int number,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageNumber(request.Cursor);

        var parameters = new Dictionary<string, string?>
        {
            ["per_page"] = NumberText.Format(pageSize),
            ["page"] = NumberText.Format(page),
        };

        var rows = await _client
            .GetAsync<List<RestIssuePayload>>(SubIssuesPath(owner, name, number), parameters, ct)
            .ConfigureAwait(false);

        var items = new List<SubIssueSummary>();

        foreach (var row in rows ?? new List<RestIssuePayload>())
        {
            items.Add(new SubIssueSummary(
                row.Number,
                row.Title ?? string.Empty,
                string.Equals(row.State, "closed", StringComparison.OrdinalIgnoreCase) ? IssueState.Closed : IssueState.Open,
                row.HtmlUrl ?? string.Empty));
        }

        // This list pages by number like the notification inbox does, so a full page means another one may
        // follow and GitHub reports no total.
        var next = items.Count == pageSize ? NumberText.Format(page + 1) : null;

        return new PagedResult<SubIssueSummary>(items, next, 0);
    }

    /// <inheritdoc />
    public async Task AddSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(subIssueNumber);

        var subIssueId = await ResolveIssueIdAsync(owner, name, subIssueNumber, IssueOperations.SubIssue, ct).ConfigureAwait(false);

        var payload = new SubIssuePayload { SubIssueId = subIssueId };

        await _client
            .SendAsync<RestIssuePayload>(HttpMethod.Post, SubIssuesPath(owner, name, number), payload, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RemoveSubIssueAsync(string owner, string name, int number, int subIssueNumber, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(subIssueNumber);

        var subIssueId = await ResolveIssueIdAsync(owner, name, subIssueNumber, IssueOperations.SubIssue, ct).ConfigureAwait(false);

        // The removal endpoint is the singular sub_issue address with the id in the body, which is what
        // GitHub's own page documents; the addition endpoint is the plural one.
        var payload = new SubIssuePayload { SubIssueId = subIssueId };

        await _client
            .SendAsync<RestIssuePayload>(HttpMethod.Delete, SubIssuePath(owner, name, number), payload, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The database id of one issue, which is the value the sub-issue endpoints take. The number is what a
    /// reader types and what the screens show, so the id is looked up rather than assumed.
    /// </summary>
    private async Task<long> ResolveIssueIdAsync(string owner, string name, int number, string operation, CancellationToken ct)
    {
        var issue = await _client
            .GetAsync<RestIssuePayload>(IssuePath(owner, name, number), query: null, ct: ct)
            .ConfigureAwait(false);

        if (issue is null || issue.Id <= 0)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.NotFound,
                operation,
                "GitHub reported no issue with that number."));
        }

        return issue.Id;
    }

    private static int PageNumber(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return 1;
        }

        return int.TryParse(cursor, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;
    }

    /// <summary>
    /// The three REST addresses these writes use, with each path segment escaped: a repository name may
    /// contain characters that would otherwise change the path. Nothing here carries the token; the one
    /// API client attaches it, which is the app's single auth path.
    /// https://docs.github.com/en/rest/issues/issues#create-an-issue
    /// https://docs.github.com/en/rest/issues/comments#create-an-issue-comment
    /// https://docs.github.com/en/rest/issues/comments#update-an-issue-comment
    /// </summary>
    private static string IssuesPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/issues";

    private static string IssuePath(string owner, string name, int number) =>
        IssuesPath(owner, name) + "/" + NumberText.Format(number);

    private static string IssueCommentsPath(string owner, string name, int number) =>
        IssuePath(owner, name, number) + "/comments";

    private static string IssueCommentPath(string owner, string name, long commentId) =>
        IssuesPath(owner, name) + "/comments/" + NumberText.Format(commentId);

    /// <summary>
    /// The sub-issue addresses: the plural one for listing and adding, the singular one for removing.
    /// https://docs.github.com/en/rest/issues/sub-issues
    /// </summary>
    private static string SubIssuesPath(string owner, string name, int number) =>
        IssuePath(owner, name, number) + "/sub_issues";

    private static string SubIssuePath(string owner, string name, int number) =>
        IssuePath(owner, name, number) + "/sub_issue";

    private static void AppendComments(List<IssueComment> comments, List<CommentNode>? nodes)
    {
        foreach (var node in nodes ?? new List<CommentNode>())
        {
            comments.Add(new IssueComment(
                node.Author?.Login ?? string.Empty,
                node.CreatedAt,
                node.Body ?? string.Empty,
                node.DatabaseId ?? 0,
                node.ViewerDidAuthor));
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

    private static List<string> RestNames(List<RestLabelPayload>? labels)
    {
        var names = new List<string>();

        foreach (var label in labels ?? new List<RestLabelPayload>())
        {
            if (!string.IsNullOrEmpty(label.Name))
            {
                names.Add(label.Name!);
            }
        }

        return names;
    }

    private static List<string> RestLogins(List<RestUserPayload>? users)
    {
        var logins = new List<string>();

        foreach (var user in users ?? new List<RestUserPayload>())
        {
            if (!string.IsNullOrEmpty(user.Login))
            {
                logins.Add(user.Login!);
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

        /// <summary>Whether the signed-in account may change this issue, which is what enables close and reopen.</summary>
        public bool ViewerCanUpdate { get; set; }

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

    /// <summary>One comment: its author, its time, its body, and the two facts the edit action needs.</summary>
    internal sealed class CommentNode
    {
        public long? DatabaseId { get; set; }

        public bool ViewerDidAuthor { get; set; }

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

    /// <summary>data.repository, for the composer's two lists.</summary>
    internal sealed class ComposerOptionsData
    {
        public ComposerRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository, with the labels and the assignable accounts the form offers.</summary>
    internal sealed class ComposerRepositoryNode
    {
        public LabelConnection? Labels { get; set; }

        public LoginConnection? AssignableUsers { get; set; }
    }

    /// <summary>A connection whose nodes carry only a login: assignable users, and the assignees of a REST reply.</summary>
    internal sealed class LoginConnection
    {
        public List<AssigneeNode>? Nodes { get; set; }
    }

    /// <summary>
    /// The body of POST /repos/{owner}/{repo}/issues. The names are lower case because they are the wire
    /// format GitHub documents, not this app's naming; a null member is left out entirely.
    /// https://docs.github.com/en/rest/issues/issues#create-an-issue
    /// </summary>
    internal sealed class CreateIssuePayload
    {
        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("labels")]
        public string[]? Labels { get; set; }

        [JsonPropertyName("assignees")]
        public string[]? Assignees { get; set; }
    }

    /// <summary>
    /// The body of the comment endpoints: POST .../issues/{number}/comments and
    /// PATCH .../issues/comments/{comment_id} both take one field named body.
    /// https://docs.github.com/en/rest/issues/comments
    /// </summary>
    internal sealed class CommentPayload
    {
        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;
    }

    /// <summary>
    /// The body of PATCH /repos/{owner}/{repo}/issues/{issue_number}: the state is the documented value
    /// open or closed, and nothing else is sent, so a title or a body cannot be changed by accident.
    /// https://docs.github.com/en/rest/issues/issues#update-an-issue
    /// </summary>
    internal sealed class IssueStatePayload
    {
        [JsonPropertyName("state")]
        public string State { get; set; } = string.Empty;
    }

    /// <summary>
    /// One issue as the REST endpoints return it. Only the members the app reads: the number the success
    /// sentence needs, the address, and the labels and assignees GitHub actually applied.
    /// </summary>
    internal sealed class RestIssuePayload
    {
        /// <summary>The database id, which is what the sub-issue endpoints take; zero when GitHub sent none.</summary>
        public long Id { get; set; }

        public int Number { get; set; }

        public string? Title { get; set; }

        /// <summary>The state as REST writes it: "open" or "closed".</summary>
        public string? State { get; set; }

        public string? HtmlUrl { get; set; }

        public List<RestLabelPayload>? Labels { get; set; }

        public List<RestUserPayload>? Assignees { get; set; }
    }

    /// <summary>
    /// The body of PATCH /repos/{owner}/{repo}/issues/{issue_number}. Every member is the field the form
    /// owns; an empty array removes every label or assignee and an empty string clears the description.
    /// https://docs.github.com/en/rest/issues/issues#update-an-issue
    /// </summary>
    internal sealed class UpdateIssuePayload
    {
        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [JsonPropertyName("labels")]
        public string[] Labels { get; set; } = Array.Empty<string>();

        [JsonPropertyName("assignees")]
        public string[] Assignees { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// The body of the two sub-issue writes: the database id of the child issue, under the name GitHub
    /// documents.
    /// https://docs.github.com/en/rest/issues/sub-issues#add-sub-issue
    /// </summary>
    internal sealed class SubIssuePayload
    {
        [JsonPropertyName("sub_issue_id")]
        public long SubIssueId { get; set; }
    }

    /// <summary>One comment as the REST endpoints return it: its id and its address.</summary>
    internal sealed class RestCommentPayload
    {
        public long Id { get; set; }

        public string? HtmlUrl { get; set; }
    }

    /// <summary>One label in a REST reply, read only for its name.</summary>
    internal sealed class RestLabelPayload
    {
        public string? Name { get; set; }
    }

    /// <summary>One account in a REST reply, read only for its login.</summary>
    internal sealed class RestUserPayload
    {
        public string? Login { get; set; }
    }
}
