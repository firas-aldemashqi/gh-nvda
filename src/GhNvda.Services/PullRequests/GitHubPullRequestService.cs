using System.Globalization;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;
using GhNvda.Services.Code;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// The pull-request surface: the list and one pull request through GraphQL, the changed files and the
/// two writes through REST.
///
/// Why that split, field by field:
///   Repository.pullRequests(first, after, states, orderBy) carries the review decision on every row,
///   which the REST list does not report at all:
///   https://docs.github.com/en/graphql/reference/objects#pullrequest
///   PullRequest.mergeable, .mergeStateStatus, .reviewDecision and .statusCheckRollup are the fields
///   that answer "can this merge, and if not, why" before anything is attempted:
///   https://docs.github.com/en/graphql/reference/enums#mergestatestatus
///   https://docs.github.com/en/graphql/reference/enums#statusstate
///   the changed files are the REST pull-request files endpoint, because it is the only one that
///   carries the unified patch of each file, which is what the diff pane reads:
///   https://docs.github.com/en/rest/pulls/pulls#list-pull-requests-files
///   a review is the REST reviews endpoint, whose event field is exactly the three verdicts:
///   https://docs.github.com/en/rest/pulls/reviews#create-a-review-for-a-pull-request
///   a merge is the REST merge endpoint, which answers whether it merged and with which commit:
///   https://docs.github.com/en/rest/pulls/pulls#merge-a-pull-request
///
/// What it will not do: report a merge that did not happen. A refusal from GitHub is thrown as a
/// classified failure, and a reply that says merged=false is thrown too, so no screen can show a
/// success sentence over a pull request that is still open.
/// </summary>
public sealed partial class GitHubPullRequestService : IPullRequestService
{
    /// <summary>The largest page GitHub serves for the list.</summary>
    private const int MaxPageSize = 100;

    /// <summary>How many comments, reviews and commits one detail request asks for.</summary>
    private const int DetailPageSize = 100;

    /// <summary>
    /// How many review conversations, and how many comments of each, one detail request asks for. A pull
    /// request with more conversations than this still reads: the rest are on GitHub, and the screen says
    /// how many it read rather than pretending the list is whole.
    /// </summary>
    private const int ThreadPageSize = 100;

    /// <summary>How many comments of one review conversation the detail request reads.</summary>
    private const int ThreadCommentPageSize = 50;

    /// <summary>
    /// How many file pages one pull request will read: five hundred changed files. Past that the diff
    /// pane would be unusable long before the request ended.
    /// </summary>
    private const int MaxFilePages = 5;

    /// <summary>The largest page the files endpoint serves.</summary>
    private const int FilePageSize = 100;

    private const string ListQuery = @"
query RepositoryPullRequests($owner: String!, $name: String!, $first: Int!, $after: String, $states: [PullRequestState!]) {
  repository(owner: $owner, name: $name) {
    pullRequests(first: $first, after: $after, states: $states, orderBy: { field: UPDATED_AT, direction: DESC }) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {
        number
        title
        state
        isDraft
        updatedAt
        reviewDecision
        author { login }
        comments { totalCount }
        headRefName
        baseRefName
      }
    }
  }
}";

    private const string DetailQuery = @"
query RepositoryPullRequest($owner: String!, $name: String!, $number: Int!, $first: Int!, $threadFirst: Int!, $commentFirst: Int!) {
  repository(owner: $owner, name: $name) {
    viewerDefaultMergeMethod
    pullRequest(number: $number) {
      number
      title
      body
      state
      isDraft
      merged
      mergeable
      mergeStateStatus
      reviewDecision
      createdAt
      updatedAt
      additions
      deletions
      changedFiles
      headRefName
      baseRefName
      headRefOid
      author { login }
      comments(first: $first) {
        totalCount
        nodes { author { login } createdAt body }
      }
      reviews(first: $first) {
        totalCount
        nodes { author { login } state submittedAt body }
      }
      commits(first: $first) {
        totalCount
        nodes {
          commit {
            oid
            messageHeadline
            committedDate
            author { name user { login } }
          }
        }
      }
      lastCommit: commits(last: 1) {
        nodes { commit { statusCheckRollup { state } } }
      }
      reviewThreads(first: $threadFirst) {
        totalCount
        nodes {
          id
          isResolved
          isOutdated
          path
          line
          comments(first: $commentFirst) {
            nodes { author { login } body createdAt path line }
          }
        }
      }
      reviewRequests(first: $threadFirst) {
        totalCount
        nodes {
          requestedReviewer {
            ... on User { login }
            ... on Team { name slug }
          }
        }
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubPullRequestService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<PullRequestSummary>> GetPullRequestsAsync(
        string owner,
        string name,
        PullRequestQuery query,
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
            ["states"] = StatesOf(query.State),
        };

        var data = await _client
            .QueryAsync<ListData>(ListQuery, variables, ct)
            .ConfigureAwait(false);

        var connection = data.Repository?.PullRequests;

        if (connection is null)
        {
            // No repository, or none this account can see: the screen says so instead of an empty list.
            return PagedResult<PullRequestSummary>.Empty;
        }

        var items = new List<PullRequestSummary>();

        foreach (var node in connection.Nodes ?? new List<PullRequestNode>())
        {
            if (node.Number <= 0)
            {
                continue;
            }

            items.Add(new PullRequestSummary(
                node.Number,
                node.Title ?? string.Empty,
                StateOf(node.State, node.Merged),
                node.IsDraft,
                node.Author?.Login ?? string.Empty,
                node.UpdatedAt,
                node.Comments?.TotalCount ?? 0,
                node.HeadRefName ?? string.Empty,
                node.BaseRefName ?? string.Empty,
                ReviewDecisionOf(node.ReviewDecision)));
        }

        var next = connection.PageInfo?.HasNextPage == true ? connection.PageInfo.EndCursor : null;

        return new PagedResult<PullRequestSummary>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<PullRequestDetail?> GetPullRequestAsync(string owner, string name, int number, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["number"] = number,
            ["first"] = DetailPageSize,
            ["threadFirst"] = ThreadPageSize,
            ["commentFirst"] = ThreadCommentPageSize,
        };

        var data = await _client
            .QueryAsync<DetailData>(DetailQuery, variables, ct)
            .ConfigureAwait(false);

        var node = data.Repository?.PullRequest;

        if (node is null)
        {
            return null;
        }

        var files = await GetFilesAsync(owner, name, number, ct).ConfigureAwait(false);

        var detail = new PullRequestDetail(
            owner + "/" + name,
            node.Number,
            node.Title ?? string.Empty,
            node.Body ?? string.Empty,
            StateOf(node.State, node.Merged),
            node.IsDraft,
            node.Author?.Login ?? string.Empty,
            node.CreatedAt,
            node.UpdatedAt,
            node.HeadRefName ?? string.Empty,
            node.BaseRefName ?? string.Empty,
            node.HeadRefOid ?? string.Empty,
            node.Additions,
            node.Deletions,
            node.ChangedFiles,
            ReviewDecisionOf(node.ReviewDecision),
            MergeableOf(node.Mergeable),
            MergeStateOf(node.MergeStateStatus),
            ChecksOf(node.LastCommit?.Nodes),
            MergeMethodOf(data.Repository?.ViewerDefaultMergeMethod),
            Comments(node.Comments?.Nodes),
            Reviews(node.Reviews?.Nodes),
            Commits(node.Commits?.Nodes),
            files)
        {
            Threads = Threads(node.ReviewThreads?.Nodes),
            RequestedReviewers = RequestedReviewers(node.ReviewRequests?.Nodes),
        };

        return detail;
    }

    /// <inheritdoc />
    public async Task<PullRequestReviewResult> SubmitReviewAsync(
        string owner,
        string name,
        int number,
        PullRequestReviewVerdict verdict,
        string body,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var text = body ?? string.Empty;

        // GitHub refuses a comment with no text, and an approval with a body is allowed. Refusing here
        // rather than at the API keeps the reason a sentence the screen already has.
        if (verdict != PullRequestReviewVerdict.Approve && text.Trim().Length == 0)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                PullRequestOperations.Review,
                "A review comment needs a body."));
        }

        var payload = new ReviewRequest
        {
            Body = text,
            Event = EventOf(verdict),
        };

        var review = await _client
            .SendAsync<ReviewNode>(HttpMethod.Post, ReviewPath(owner, name, number), payload, ct)
            .ConfigureAwait(false);

        return new PullRequestReviewResult(
            ReviewStateOf(review?.State),
            review?.User?.Login ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<PullRequestMergeResult> MergeAsync(
        string owner,
        string name,
        int number,
        PullRequestMergeMethod method,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var payload = new MergeRequest
        {
            MergeMethod = MethodToken(method),
        };

        var merged = await _client
            .SendAsync<MergeResponse>(HttpMethod.Put, MergePath(owner, name, number), payload, ct)
            .ConfigureAwait(false);

        if (merged is null || !merged.Merged)
        {
            // GitHub answered without merging. That is a failure, and it must never read as a success.
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                PullRequestOperations.Merge,
                "GitHub did not merge the pull request."));
        }

        return new PullRequestMergeResult(true, merged.Sha ?? string.Empty);
    }

    /// <summary>Reads every changed file of a pull request, with the patch of each, up to the page cap.</summary>
    private async Task<IReadOnlyList<ChangedFile>> GetFilesAsync(string owner, string name, int number, CancellationToken ct)
    {
        var files = new List<ChangedFile>();
        var page = 1;

        while (page <= MaxFilePages)
        {
            var query = new Dictionary<string, string?>
            {
                ["per_page"] = FilePageSize.ToString(CultureInfo.InvariantCulture),
                ["page"] = page.ToString(CultureInfo.InvariantCulture),
            };

            var nodes = await _client
                .GetAsync<List<FileNode>>(FilesPath(owner, name, number), query, ct)
                .ConfigureAwait(false);

            if (nodes is null || nodes.Count == 0)
            {
                break;
            }

            foreach (var node in nodes)
            {
                if (string.IsNullOrEmpty(node.Filename))
                {
                    continue;
                }

                files.Add(new ChangedFile(
                    node.Filename!,
                    FileStatusOf(node.Status),
                    node.Additions,
                    node.Deletions,
                    node.Patch));
            }

            if (nodes.Count < FilePageSize)
            {
                break;
            }

            page++;
        }

        return files;
    }

    private static IReadOnlyList<PullRequestComment> Comments(List<CommentNode>? nodes)
    {
        var comments = new List<PullRequestComment>();

        foreach (var node in nodes ?? new List<CommentNode>())
        {
            comments.Add(new PullRequestComment(node.Author?.Login ?? string.Empty, node.CreatedAt, node.Body ?? string.Empty));
        }

        return comments;
    }

    private static IReadOnlyList<PullRequestReview> Reviews(List<ReviewSummaryNode>? nodes)
    {
        var reviews = new List<PullRequestReview>();

        foreach (var node in nodes ?? new List<ReviewSummaryNode>())
        {
            reviews.Add(new PullRequestReview(
                node.Author?.Login ?? string.Empty,
                ReviewStateOf(node.State),
                node.SubmittedAt ?? default,
                node.Body ?? string.Empty));
        }

        return reviews;
    }

    private static IReadOnlyList<PullRequestCommit> Commits(List<CommitConnectionNode>? nodes)
    {
        var commits = new List<PullRequestCommit>();

        foreach (var node in nodes ?? new List<CommitConnectionNode>())
        {
            var commit = node.Commit;

            if (commit is null || string.IsNullOrEmpty(commit.Oid))
            {
                continue;
            }

            var login = commit.Author?.User?.Login;
            var author = string.IsNullOrEmpty(login) ? commit.Author?.Name ?? string.Empty : login!;

            commits.Add(new PullRequestCommit(
                commit.Oid!,
                commit.MessageHeadline ?? string.Empty,
                author,
                commit.CommittedDate));
        }

        return commits;
    }

    /// <summary>
    /// The review conversations, each with its comments and its resolved state. A thread GitHub reports
    /// without an id is dropped: nothing could be done with it, and a row that cannot be resolved would
    /// read as a broken button.
    /// </summary>
    private static IReadOnlyList<PullRequestReviewThread> Threads(List<ReviewThreadNode>? nodes)
    {
        var threads = new List<PullRequestReviewThread>();

        foreach (var node in nodes ?? new List<ReviewThreadNode>())
        {
            if (string.IsNullOrEmpty(node.Id))
            {
                continue;
            }

            var comments = new List<PullRequestThreadComment>();

            foreach (var comment in node.Comments?.Nodes ?? new List<ThreadCommentNode>())
            {
                comments.Add(new PullRequestThreadComment(
                    comment.Author?.Login ?? string.Empty,
                    comment.CreatedAt,
                    comment.Body ?? string.Empty,
                    comment.Path ?? node.Path ?? string.Empty,
                    comment.Line ?? node.Line ?? 0));
            }

            threads.Add(new PullRequestReviewThread(
                node.Id!,
                node.IsResolved,
                node.IsOutdated,
                node.Path ?? string.Empty,
                node.Line ?? 0,
                comments));
        }

        return threads;
    }

    /// <summary>
    /// Who GitHub asks for a review. A user carries a login and a team a slug, which is the same split the
    /// request endpoint takes back; a team with no slug falls back to its name so the row is still readable.
    /// </summary>
    private static IReadOnlyList<PullRequestReviewer> RequestedReviewers(List<ReviewRequestNode>? nodes)
    {
        var reviewers = new List<PullRequestReviewer>();

        foreach (var node in nodes ?? new List<ReviewRequestNode>())
        {
            var reviewer = node.RequestedReviewer;

            if (reviewer is null)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(reviewer.Login))
            {
                reviewers.Add(PullRequestReviewer.User(reviewer.Login!));
            }
            else if (!string.IsNullOrEmpty(reviewer.Slug))
            {
                reviewers.Add(PullRequestReviewer.Team(reviewer.Slug!));
            }
            else if (!string.IsNullOrEmpty(reviewer.Name))
            {
                reviewers.Add(PullRequestReviewer.Team(reviewer.Name!));
            }
        }

        return reviewers;
    }

    /// <summary>
    /// The combined check state of the head commit. GitHub reports it on the last commit of the pull
    /// request, and a pull request with no checks reports nothing at all, which is its own state.
    /// </summary>
    private static PullRequestChecks ChecksOf(List<LastCommitNode>? nodes)
    {
        var node = nodes is { Count: > 0 } ? nodes[0] : null;
        var token = node?.Commit?.StatusCheckRollup?.State;

        return ChecksOf(token);
    }

    /// <summary>The states the list asks for. A merged pull request is closed on GitHub, so "closed" asks for both.</summary>
    private static string[] StatesOf(PullRequestStateFilter state) => state switch
    {
        PullRequestStateFilter.Open => new[] { "OPEN" },
        PullRequestStateFilter.Closed => new[] { "CLOSED", "MERGED" },
        _ => new[] { "OPEN", "CLOSED", "MERGED" },
    };

    private static PullRequestState StateOf(string? token, bool merged)
    {
        var value = (token ?? string.Empty).Trim().ToUpperInvariant();

        if (merged || value == "MERGED")
        {
            return PullRequestState.Merged;
        }

        return value == "CLOSED" ? PullRequestState.Closed : PullRequestState.Open;
    }

    private static ReviewDecision ReviewDecisionOf(string? token) => (token ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "APPROVED" => ReviewDecision.Approved,
        "CHANGES_REQUESTED" => ReviewDecision.ChangesRequested,
        "REVIEW_REQUIRED" => ReviewDecision.Required,
        _ => ReviewDecision.None,
    };

    private static PullRequestMergeable MergeableOf(string? token) => (token ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "MERGEABLE" => PullRequestMergeable.Mergeable,
        "CONFLICTING" => PullRequestMergeable.Conflicting,
        _ => PullRequestMergeable.Unknown,
    };

    private static PullRequestMergeState MergeStateOf(string? token) => (token ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "CLEAN" => PullRequestMergeState.Clean,
        "BEHIND" => PullRequestMergeState.Behind,
        "BLOCKED" => PullRequestMergeState.Blocked,
        "DIRTY" => PullRequestMergeState.Dirty,
        "DRAFT" => PullRequestMergeState.Draft,
        "HAS_HOOKS" => PullRequestMergeState.HasHooks,
        "UNSTABLE" => PullRequestMergeState.Unstable,
        _ => PullRequestMergeState.Unknown,
    };

    private static PullRequestChecks ChecksOf(string? token) => (token ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "SUCCESS" => PullRequestChecks.Success,
        "FAILURE" => PullRequestChecks.Failure,
        "ERROR" => PullRequestChecks.Error,
        "PENDING" => PullRequestChecks.Pending,
        "EXPECTED" => PullRequestChecks.Expected,
        _ => PullRequestChecks.None,
    };

    private static PullRequestMergeMethod MergeMethodOf(string? token) => (token ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "SQUASH" => PullRequestMergeMethod.Squash,
        "REBASE" => PullRequestMergeMethod.Rebase,
        _ => PullRequestMergeMethod.Merge,
    };

    private static PullRequestReviewState ReviewStateOf(string? token) => (token ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "APPROVED" => PullRequestReviewState.Approved,
        "CHANGES_REQUESTED" => PullRequestReviewState.ChangesRequested,
        "COMMENTED" => PullRequestReviewState.Commented,
        "DISMISSED" => PullRequestReviewState.Dismissed,
        "PENDING" => PullRequestReviewState.Pending,
        _ => PullRequestReviewState.Unknown,
    };

    private static string EventOf(PullRequestReviewVerdict verdict) => verdict switch
    {
        PullRequestReviewVerdict.Approve => "APPROVE",
        PullRequestReviewVerdict.RequestChanges => "REQUEST_CHANGES",
        _ => "COMMENT",
    };

    private static string MethodToken(PullRequestMergeMethod method) => method switch
    {
        PullRequestMergeMethod.Squash => "squash",
        PullRequestMergeMethod.Rebase => "rebase",
        _ => "merge",
    };

    private static CommitFileStatus FileStatusOf(string? status) => status switch
    {
        "added" => CommitFileStatus.Added,
        "removed" => CommitFileStatus.Removed,
        "renamed" => CommitFileStatus.Renamed,
        "modified" or "changed" => CommitFileStatus.Modified,
        _ => CommitFileStatus.Other,
    };

    private static string RepositoryPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name);

    private static string FilesPath(string owner, string name, int number) =>
        RepositoryPath(owner, name) + "/pulls/" + number.ToString(CultureInfo.InvariantCulture) + "/files";

    private static string ReviewPath(string owner, string name, int number) =>
        RepositoryPath(owner, name) + "/pulls/" + number.ToString(CultureInfo.InvariantCulture) + "/reviews";

    private static string MergePath(string owner, string name, int number) =>
        RepositoryPath(owner, name) + "/pulls/" + number.ToString(CultureInfo.InvariantCulture) + "/merge";

    /// <summary>data.repository, for the list query.</summary>
    internal sealed class ListData
    {
        public ListRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository, for the detail query: the merge method and the pull request.</summary>
    internal sealed class DetailData
    {
        public DetailRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository with its connection of pull requests.</summary>
    internal sealed class ListRepositoryNode
    {
        public PullRequestConnection? PullRequests { get; set; }
    }

    /// <summary>data.repository with the viewer's merge method and the one pull request.</summary>
    internal sealed class DetailRepositoryNode
    {
        /// <summary>The method GitHub would use if the app did not name one.</summary>
        public string? ViewerDefaultMergeMethod { get; set; }

        public PullRequestNode? PullRequest { get; set; }
    }

    /// <summary>The page of pull requests: a total, a page cursor and the rows.</summary>
    internal sealed class PullRequestConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<PullRequestNode>? Nodes { get; set; }
    }

    /// <summary>One page cursor: whether another page exists and where it starts.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }

    /// <summary>
    /// One pull request, as both the list and the detail read it. The shape of the JSON decides which of
    /// these are filled: the list leaves the body and the counts out, the detail asks for them.
    /// </summary>
    internal sealed class PullRequestNode
    {
        public int Number { get; set; }

        public string? Title { get; set; }

        public string? Body { get; set; }

        public string? State { get; set; }

        public bool IsDraft { get; set; }

        public bool Merged { get; set; }

        public string? Mergeable { get; set; }

        public string? MergeStateStatus { get; set; }

        public string? ReviewDecision { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public int Additions { get; set; }

        public int Deletions { get; set; }

        public int ChangedFiles { get; set; }

        public string? HeadRefName { get; set; }

        public string? BaseRefName { get; set; }

        public string? HeadRefOid { get; set; }

        public ActorNode? Author { get; set; }

        public CommentsConnection? Comments { get; set; }

        public ReviewsConnection? Reviews { get; set; }

        public CommitConnection? Commits { get; set; }

        /// <summary>The aliased last commit, read only for the combined check state.</summary>
        public LastCommitConnection? LastCommit { get; set; }

        /// <summary>The review conversations, with whether each is resolved.</summary>
        public ReviewThreadConnection? ReviewThreads { get; set; }

        /// <summary>Who GitHub asks for a review right now.</summary>
        public ReviewRequestConnection? ReviewRequests { get; set; }
    }

    /// <summary>A GitHub account, read only for its login.</summary>
    internal sealed class ActorNode
    {
        public string? Login { get; set; }
    }

    /// <summary>The comments of a pull request: how many, and the first page of them.</summary>
    internal sealed class CommentsConnection
    {
        public int TotalCount { get; set; }

        public List<CommentNode>? Nodes { get; set; }
    }

    /// <summary>One comment: who, when and what it said.</summary>
    internal sealed class CommentNode
    {
        public ActorNode? Author { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public string? Body { get; set; }
    }

    /// <summary>The reviews of a pull request: how many, and the first page of them.</summary>
    internal sealed class ReviewsConnection
    {
        public int TotalCount { get; set; }

        public List<ReviewSummaryNode>? Nodes { get; set; }
    }

    /// <summary>One review as the conversation lists it.</summary>
    internal sealed class ReviewSummaryNode
    {
        public ActorNode? Author { get; set; }

        public string? State { get; set; }

        public DateTimeOffset? SubmittedAt { get; set; }

        public string? Body { get; set; }
    }

    /// <summary>The commits of a pull request: how many, and the first page of them.</summary>
    internal sealed class CommitConnection
    {
        public int TotalCount { get; set; }

        public List<CommitConnectionNode>? Nodes { get; set; }
    }

    /// <summary>One node of the commit connection.</summary>
    internal sealed class CommitConnectionNode
    {
        public CommitBodyNode? Commit { get; set; }
    }

    /// <summary>One commit: its hash, its headline, when and by whom.</summary>
    internal sealed class CommitBodyNode
    {
        public string? Oid { get; set; }

        public string? MessageHeadline { get; set; }

        public DateTimeOffset CommittedDate { get; set; }

        public CommitAuthorNode? Author { get; set; }

        public StatusCheckRollupNode? StatusCheckRollup { get; set; }
    }

    /// <summary>Commit.author: the git name, and the GitHub login when the email matches an account.</summary>
    internal sealed class CommitAuthorNode
    {
        public string? Name { get; set; }

        public ActorNode? User { get; set; }
    }

    /// <summary>The rollup of every check that reported on one commit: one combined state.</summary>
    internal sealed class StatusCheckRollupNode
    {
        public string? State { get; set; }
    }

    /// <summary>The last commit of the pull request, read only for its rollup.</summary>
    internal sealed class LastCommitConnection
    {
        public List<LastCommitNode>? Nodes { get; set; }
    }

    /// <summary>One node of the last-commit connection.</summary>
    internal sealed class LastCommitNode
    {
        public CommitBodyNode? Commit { get; set; }
    }

    /// <summary>One changed file: its path, its status, its line counts and its unified patch.</summary>
    internal sealed class FileNode
    {
        public string? Filename { get; set; }

        public string? Status { get; set; }

        public int Additions { get; set; }

        public int Deletions { get; set; }

        public string? Patch { get; set; }
    }

    /// <summary>The body of a review: the reviewer's words and the verdict.</summary>
    internal sealed class ReviewRequest
    {
        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [JsonPropertyName("event")]
        public string Event { get; set; } = string.Empty;
    }

    /// <summary>The review GitHub created, read only for its state and its author.</summary>
    internal sealed class ReviewNode
    {
        public string? State { get; set; }

        public ActorNode? User { get; set; }
    }

    /// <summary>The body of a merge: the method, which is the only thing this app chooses.</summary>
    internal sealed class MergeRequest
    {
        [JsonPropertyName("merge_method")]
        public string MergeMethod { get; set; } = string.Empty;
    }

    /// <summary>What a merge answered: whether it merged, and the commit it created.</summary>
    internal sealed class MergeResponse
    {
        [JsonPropertyName("merged")]
        public bool Merged { get; set; }

        [JsonPropertyName("sha")]
        public string? Sha { get; set; }
    }

    /// <summary>The review conversations of one pull request: how many, and the first page of them.</summary>
    internal sealed class ReviewThreadConnection
    {
        public int TotalCount { get; set; }

        public List<ReviewThreadNode>? Nodes { get; set; }
    }

    /// <summary>
    /// One review conversation: where it sits in the diff, whether it is resolved, and its comments. A
    /// thread that is not on a line reports no line, which is its own state.
    /// </summary>
    internal sealed class ReviewThreadNode
    {
        public string? Id { get; set; }

        public bool IsResolved { get; set; }

        public bool IsOutdated { get; set; }

        public string? Path { get; set; }

        public int? Line { get; set; }

        public ThreadCommentConnection? Comments { get; set; }
    }

    /// <summary>The comments of one review conversation: how many, and the first page of them.</summary>
    internal sealed class ThreadCommentConnection
    {
        public int TotalCount { get; set; }

        public List<ThreadCommentNode>? Nodes { get; set; }
    }

    /// <summary>One comment of a review conversation.</summary>
    internal sealed class ThreadCommentNode
    {
        public ActorNode? Author { get; set; }

        public string? Body { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public string? Path { get; set; }

        public int? Line { get; set; }
    }

    /// <summary>The review requests of one pull request: how many, and the first page of them.</summary>
    internal sealed class ReviewRequestConnection
    {
        public int TotalCount { get; set; }

        public List<ReviewRequestNode>? Nodes { get; set; }
    }

    /// <summary>One review request, wrapped around the reviewer GitHub names.</summary>
    internal sealed class ReviewRequestNode
    {
        public RequestedReviewerNode? RequestedReviewer { get; set; }
    }

    /// <summary>
    /// One requested reviewer. GitHub's union carries a login for a user and a name with a slug for a team,
    /// and the shape of the reply says which one this is.
    /// </summary>
    internal sealed class RequestedReviewerNode
    {
        public string? Login { get; set; }

        public string? Name { get; set; }

        public string? Slug { get; set; }
    }
}
