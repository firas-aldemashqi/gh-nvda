using System.Globalization;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// The rest of the pull-request surface: the branches a pull request is opened from and into, one comment
/// on one line of the diff (which is also how a suggestion is sent), the review conversations and their
/// resolved state, and asking an account or a team for a review.
///
/// Which endpoint answers which question, and why:
///   the branches are GraphQL, so the default branch and the branch list arrive in one request instead of
///   two: Repository.refs(refPrefix: "refs/heads/") and Repository.defaultBranchRef
///   https://docs.github.com/en/graphql/reference/objects#ref
///   a line comment is the REST review-comment endpoint, which takes the path, the line, the side of the
///   diff and the commit the comment is anchored to:
///   https://docs.github.com/en/rest/pulls/comments#create-a-review-comment-for-a-pull-request
///   a suggestion is that same call: GitHub renders a body that carries its own suggestion fence as a
///   change the reader can apply, so there is no second endpoint and no second way to lose a comment:
///   https://docs.github.com/en/rest/pulls/comments#create-a-review-comment-for-a-pull-request
///   the conversations are GraphQL, because only GraphQL exposes a thread and whether it is resolved, and
///   resolving one is a GraphQL mutation:
///   https://docs.github.com/en/graphql/reference/objects#pullrequestreviewthread
///   https://docs.github.com/en/graphql/reference/mutations#resolvereviewthread
///   https://docs.github.com/en/graphql/reference/mutations#unresolvereviewthread
///   who may review is the collaborators endpoint plus the repository's teams, and asking is the
///   requested-reviewers endpoint, whose two arrays are logins and team slugs:
///   https://docs.github.com/en/rest/collaborators/collaborators#list-repository-collaborators
///   https://docs.github.com/en/rest/teams/teams#list-teams
///   https://docs.github.com/en/rest/pulls/review-requests#request-reviewers-for-a-pull-request
///
/// What it will not do: report a write that did not happen. Every one of these throws a classified failure
/// when GitHub refuses, and nothing here answers with a sentence of its own.
/// </summary>
public sealed partial class GitHubPullRequestService
{
    /// <summary>How many branches, collaborators and teams one read asks for.</summary>
    private const int PeoplePageSize = 100;

    private const string BranchesQuery = @"
query RepositoryBranches($owner: String!, $name: String!, $first: Int!) {
  repository(owner: $owner, name: $name) {
    defaultBranchRef { name }
    refs(refPrefix: ""refs/heads/"", first: $first, orderBy: { field: ALPHABETICAL, direction: ASC }) {
      totalCount
      nodes {
        name
        target { ... on Commit { oid } }
      }
    }
  }
}";

    private const string ResolveThreadMutation = @"
mutation ResolveReviewThread($threadId: ID!) {
  resolveReviewThread(input: { threadId: $threadId }) {
    thread { id isResolved }
  }
}";

    private const string UnresolveThreadMutation = @"
mutation UnresolveReviewThread($threadId: ID!) {
  unresolveReviewThread(input: { threadId: $threadId }) {
    thread { id isResolved }
  }
}";

    /// <inheritdoc />
    public async Task<PullRequestBranchList> GetBranchesAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = PeoplePageSize,
        };

        var data = await _client
            .QueryAsync<BranchesData>(BranchesQuery, variables, ct)
            .ConfigureAwait(false);

        var repository = data.Repository;

        if (repository is null)
        {
            // No repository, or none this account can see: the form says so instead of offering nothing.
            return PullRequestBranchList.Empty;
        }

        var defaultBranch = repository.DefaultBranchRef?.Name ?? string.Empty;
        var branches = new List<PullRequestBranch>();

        foreach (var node in repository.Refs?.Nodes ?? new List<BranchNode>())
        {
            if (string.IsNullOrWhiteSpace(node.Name))
            {
                continue;
            }

            branches.Add(new PullRequestBranch(
                node.Name!,
                node.Target?.Oid ?? string.Empty,
                string.Equals(node.Name, defaultBranch, StringComparison.Ordinal)));
        }

        return new PullRequestBranchList(branches, defaultBranch);
    }

    /// <inheritdoc />
    public async Task<PullRequestLineComment> AddLineCommentAsync(
        string owner,
        string name,
        int number,
        PullRequestLineCommentDraft comment,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentNullException.ThrowIfNull(comment);

        // GitHub refuses a comment with no body and a comment with no path. Refusing here keeps the reason
        // a sentence the screen already has, instead of a 422 the reader has to interpret.
        if (string.IsNullOrWhiteSpace(comment.Body) || string.IsNullOrWhiteSpace(comment.Path) || comment.Line <= 0)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                PullRequestOperations.LineComment,
                "A line comment needs a body, a path and a line."));
        }

        var payload = new LineCommentRequest
        {
            Body = comment.Body,
            CommitId = comment.CommitSha,
            Path = comment.Path,
            Line = comment.Line,
            Side = comment.Side == PullRequestDiffSide.Left ? "LEFT" : "RIGHT",
        };

        var reply = await _client
            .SendAsync<LineCommentNode>(HttpMethod.Post, CommentsPath(owner, name, number), payload, ct)
            .ConfigureAwait(false);

        if (reply is null || reply.Id <= 0)
        {
            // GitHub answered without the comment it should have created. That is a failure, and it must
            // never read as a comment that was added.
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                PullRequestOperations.LineComment,
                "GitHub did not return the line comment it was asked to create."));
        }

        return new PullRequestLineComment(
            reply.Id,
            reply.Path ?? comment.Path,
            reply.Line is { } answeredLine && answeredLine > 0 ? answeredLine : comment.Line,
            reply.Side is not null && reply.Side.Equals("LEFT", StringComparison.OrdinalIgnoreCase)
                ? PullRequestDiffSide.Left
                : PullRequestDiffSide.Right,
            reply.User?.Login ?? string.Empty,
            reply.Body ?? comment.Body,
            reply.CreatedAt ?? DateTimeOffset.UtcNow,
            reply.HtmlUrl ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<PullRequestThreadState> SetThreadResolvedAsync(
        string owner,
        string name,
        int number,
        string threadId,
        bool resolved,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(threadId);

        // The mutation itself names the thread and nothing else; the owner, name and number are validated
        // here so this call reads like every other call on the service, and so a caller that mixed two
        // pull requests up fails before anything is sent.

        var variables = new Dictionary<string, object?>
        {
            ["threadId"] = threadId,
        };

        var query = resolved ? ResolveThreadMutation : UnresolveThreadMutation;

        var data = await _client
            .QueryAsync<ThreadMutationData>(query, variables, ct)
            .ConfigureAwait(false);

        var thread = resolved ? data.ResolveReviewThread?.Thread : data.UnresolveReviewThread?.Thread;

        if (thread is null || string.IsNullOrEmpty(thread.Id))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                PullRequestOperations.Thread,
                "GitHub did not return the review thread whose state it was asked to change."));
        }

        // The answer, not the request, decides what the screen says: a thread GitHub reports as still open
        // after an unresolve is open, whatever was asked for.
        return new PullRequestThreadState(thread.Id!, thread.IsResolved);
    }

    /// <inheritdoc />
    public async Task<PullRequestReviewerCandidates> GetReviewerCandidatesAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var page = new Dictionary<string, string?>
        {
            ["per_page"] = PeoplePageSize.ToString(CultureInfo.InvariantCulture),
        };

        var people = await _client
            .GetAsync<List<CollaboratorNode>>(RepositoryPath(owner, name) + "/collaborators", page, ct)
            .ConfigureAwait(false);

        var users = new List<string>();

        foreach (var person in people ?? new List<CollaboratorNode>())
        {
            if (!string.IsNullOrWhiteSpace(person.Login))
            {
                users.Add(person.Login!);
            }
        }

        var teams = await GetTeamsAsync(owner, name, page, ct).ConfigureAwait(false);

        return new PullRequestReviewerCandidates(users, teams);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PullRequestReviewer>> RequestReviewersAsync(
        string owner,
        string name,
        int number,
        IReadOnlyList<string> users,
        IReadOnlyList<string> teams,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(teams);

        var requestedUsers = users.Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
        var requestedTeams = teams.Where(value => !string.IsNullOrWhiteSpace(value)).ToList();

        if (requestedUsers.Count == 0 && requestedTeams.Count == 0)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                PullRequestOperations.Reviewers,
                "A review request needs at least one reviewer."));
        }

        var payload = new RequestReviewersRequest
        {
            Reviewers = requestedUsers,
            TeamReviewers = requestedTeams,
        };

        var reply = await _client
            .SendAsync<RequestReviewersResponse>(HttpMethod.Post, RequestedReviewersPath(owner, name, number), payload, ct)
            .ConfigureAwait(false);

        // GitHub answers with the pull request, whose two arrays are what it now asks. When the body is
        // empty the request still succeeded, so the reviewers that were asked are the answer.
        var accepted = new List<PullRequestReviewer>();

        foreach (var person in reply?.RequestedReviewers ?? new List<CollaboratorNode>())
        {
            if (!string.IsNullOrWhiteSpace(person.Login))
            {
                accepted.Add(PullRequestReviewer.User(person.Login!));
            }
        }

        foreach (var team in reply?.RequestedTeams ?? new List<TeamNode>())
        {
            if (!string.IsNullOrWhiteSpace(team.Slug))
            {
                accepted.Add(PullRequestReviewer.Team(team.Slug!));
            }
        }

        if (accepted.Count > 0)
        {
            return accepted;
        }

        return requestedUsers.Select(PullRequestReviewer.User)
            .Concat(requestedTeams.Select(PullRequestReviewer.Team))
            .ToList();
    }

    /// <summary>
    /// The teams of the repository's organization. A repository owned by a person has none, and an account
    /// that may not read them gets the same answer from GitHub, so both mean "no team to offer" and neither
    /// is allowed to fail the whole list of reviewers.
    /// </summary>
    private async Task<List<string>> GetTeamsAsync(
        string owner,
        string name,
        IReadOnlyDictionary<string, string?> page,
        CancellationToken ct)
    {
        var teams = new List<string>();

        try
        {
            var nodes = await _client
                .GetAsync<List<TeamNode>>(RepositoryPath(owner, name) + "/teams", page, ct)
                .ConfigureAwait(false);

            foreach (var team in nodes ?? new List<TeamNode>())
            {
                if (!string.IsNullOrWhiteSpace(team.Slug))
                {
                    teams.Add(team.Slug!);
                }
            }
        }
        catch (GitHubException failure) when (failure.Error.Kind is GitHubErrorKind.NotFound or GitHubErrorKind.Permission)
        {
            return teams;
        }

        return teams;
    }

    private static string CommentsPath(string owner, string name, int number) =>
        RepositoryPath(owner, name) + "/pulls/" + number.ToString(CultureInfo.InvariantCulture) + "/comments";

    private static string RequestedReviewersPath(string owner, string name, int number) =>
        RepositoryPath(owner, name) + "/pulls/" + number.ToString(CultureInfo.InvariantCulture) + "/requested_reviewers";

    /// <summary>data.repository, for the branch query.</summary>
    internal sealed class BranchesData
    {
        public BranchesRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository with the default branch and the branch connection.</summary>
    internal sealed class BranchesRepositoryNode
    {
        public BranchNameNode? DefaultBranchRef { get; set; }

        public BranchConnection? Refs { get; set; }
    }

    /// <summary>A ref read only for its name.</summary>
    internal sealed class BranchNameNode
    {
        public string? Name { get; set; }
    }

    /// <summary>The branch connection: how many, and the first page of them.</summary>
    internal sealed class BranchConnection
    {
        public int TotalCount { get; set; }

        public List<BranchNode>? Nodes { get; set; }
    }

    /// <summary>One branch: its name and the commit it points at.</summary>
    internal sealed class BranchNode
    {
        public string? Name { get; set; }

        public BranchTargetNode? Target { get; set; }
    }

    /// <summary>Branch.target, narrowed to a commit: the hash the branch is on.</summary>
    internal sealed class BranchTargetNode
    {
        public string? Oid { get; set; }
    }

    /// <summary>The body of a line comment: the words, the anchor, and which side of the diff.</summary>
    internal sealed class LineCommentRequest
    {
        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [JsonPropertyName("commit_id")]
        public string CommitId { get; set; } = string.Empty;

        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        [JsonPropertyName("line")]
        public int Line { get; set; }

        [JsonPropertyName("side")]
        public string Side { get; set; } = "RIGHT";
    }

    /// <summary>The comment GitHub created, read for where it landed and who wrote it.</summary>
    internal sealed class LineCommentNode
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("line")]
        public int? Line { get; set; }

        [JsonPropertyName("side")]
        public string? Side { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset? CreatedAt { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("user")]
        public ActorNode? User { get; set; }
    }

    /// <summary>What a resolve or an unresolve answered: the thread, with its new state.</summary>
    internal sealed class ThreadMutationData
    {
        [JsonPropertyName("resolveReviewThread")]
        public ThreadMutationPayload? ResolveReviewThread { get; set; }

        [JsonPropertyName("unresolveReviewThread")]
        public ThreadMutationPayload? UnresolveReviewThread { get; set; }
    }

    /// <summary>The one object a thread mutation returns.</summary>
    internal sealed class ThreadMutationPayload
    {
        public ThreadStateNode? Thread { get; set; }
    }

    /// <summary>One thread as a mutation answers it: its id and whether it is resolved.</summary>
    internal sealed class ThreadStateNode
    {
        public string? Id { get; set; }

        public bool IsResolved { get; set; }
    }

    /// <summary>One collaborator, read only for its login.</summary>
    internal sealed class CollaboratorNode
    {
        [JsonPropertyName("login")]
        public string? Login { get; set; }
    }

    /// <summary>One team, read only for its slug, which is what a review request takes.</summary>
    internal sealed class TeamNode
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("slug")]
        public string? Slug { get; set; }
    }

    /// <summary>The body of a review request: the logins and the team slugs.</summary>
    internal sealed class RequestReviewersRequest
    {
        [JsonPropertyName("reviewers")]
        public List<string> Reviewers { get; set; } = new();

        [JsonPropertyName("team_reviewers")]
        public List<string> TeamReviewers { get; set; } = new();
    }

    /// <summary>What a review request answered: who the pull request now asks.</summary>
    internal sealed class RequestReviewersResponse
    {
        [JsonPropertyName("requested_reviewers")]
        public List<CollaboratorNode>? RequestedReviewers { get; set; }

        [JsonPropertyName("requested_teams")]
        public List<TeamNode>? RequestedTeams { get; set; }
    }
}
