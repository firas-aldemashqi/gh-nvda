using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Profiles;

/// <summary>
/// The profile surface, read through GraphQL. One query answers the whole profile: the name, the login,
/// the bio and the four counts, so a screen fills its fact rows from one round trip instead of seven.
///
/// Every field and argument below is from GitHub's schema, not from memory:
///   User.login, .name, .bio, .url
///   User.repositories(first, after, ownerAffiliations, orderBy) and User.starredRepositories(first, after)
///   User.followers { totalCount }, User.following { totalCount }
///   RepositoryAffiliation (OWNER, COLLABORATOR, ORGANIZATION_MEMBER)
///   RepositoryOrderField (CREATED_AT, NAME, PUSHED_AT, STARGAZERS, UPDATED_AT)
///   Query.viewer (User!) and Query.user(login: String!) (User)
///   PageInfo.hasNextPage, .endCursor
///   https://docs.github.com/en/graphql/reference/users
///   https://docs.github.com/en/graphql/reference/enums#repositoryaffiliation
///   https://docs.github.com/en/graphql/reference/enums#repositoryorderfield
///
/// The starred list reads <c>edges { node }</c> rather than <c>nodes</c> on purpose: the star's own time
/// lives on the edge, and the edge's node is the repository in every version of that connection, so this
/// query does not depend on which of the two node shapes the service returns today.
/// </summary>
public sealed class GitHubProfileService : IProfileService
{
    /// <summary>The largest page GitHub serves in one connection request.</summary>
    private const int MaxPageSize = 100;

    /// <summary>The repository fields both lists return, identical to the repository list's own selection.</summary>
    private const string RepositorySelection = @"
        databaseId
        name
        owner { login }
        description
        isPrivate
        defaultBranchRef { name }
        primaryLanguage { name }
        stargazerCount
        updatedAt";

    /// <summary>
    /// The profile fields. The repository count asks for the repositories the account owns, which is
    /// what GitHub's own profile shows as "Repositories", not every repository it can see.
    /// </summary>
    private const string ProfileSelection = @"
        login
        name
        bio
        url
        repositories(ownerAffiliations: [OWNER]) { totalCount }
        followers { totalCount }
        following { totalCount }
        starredRepositories { totalCount }";

    private const string ViewerProfileQuery = @"
query ViewerProfile {
  viewer {" + ProfileSelection + @"
  }
}";

    private const string UserProfileQuery = @"
query UserProfile($login: String!) {
  user(login: $login) {" + ProfileSelection + @"
  }
}";

    private const string OwnedRepositoriesQuery = @"
query UserOwnedRepositories($login: String!, $first: Int!, $after: String) {
  user(login: $login) {
    repositories(
      first: $first
      after: $after
      ownerAffiliations: [OWNER]
      orderBy: { field: UPDATED_AT, direction: DESC }
    ) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {" + RepositorySelection + @"
      }
    }
  }
}";

    private const string StarredRepositoriesQuery = @"
query UserStarredRepositories($login: String!, $first: Int!, $after: String) {
  user(login: $login) {
    starredRepositories(first: $first, after: $after) {
      totalCount
      pageInfo { hasNextPage endCursor }
      edges {
        node {" + RepositorySelection + @"
        }
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubProfileService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<UserProfile?> GetProfileAsync(string? login, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(login))
        {
            var viewer = await _client.QueryAsync<ViewerProfileData>(ViewerProfileQuery, null, ct).ConfigureAwait(false);

            return viewer.Viewer is null ? null : ToProfile(viewer.Viewer, isViewer: true);
        }

        var variables = new Dictionary<string, object?>
        {
            ["login"] = login,
        };

        var data = await _client.QueryAsync<UserProfileData>(UserProfileQuery, variables, ct).ConfigureAwait(false);

        return data.User is null ? null : ToProfile(data.User, isViewer: false);
    }

    /// <inheritdoc />
    public Task<PagedResult<RepositorySummary>> GetOwnedRepositoriesAsync(string login, PagedRequest request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentNullException.ThrowIfNull(request);

        return FetchRepositoriesAsync(login, request, OwnedRepositoriesQuery, starred: false, ct);
    }

    /// <inheritdoc />
    public Task<PagedResult<RepositorySummary>> GetStarredRepositoriesAsync(string login, PagedRequest request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentNullException.ThrowIfNull(request);

        return FetchRepositoriesAsync(login, request, StarredRepositoriesQuery, starred: true, ct);
    }

    private async Task<PagedResult<RepositorySummary>> FetchRepositoriesAsync(
        string login,
        PagedRequest request,
        string query,
        bool starred,
        CancellationToken ct)
    {
        var variables = new Dictionary<string, object?>
        {
            ["login"] = login,
            ["first"] = ClampPageSize(request.PageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client.QueryAsync<ProfileRepositoriesData>(query, variables, ct).ConfigureAwait(false);
        var user = data.User;

        if (user is null)
        {
            return PagedResult<RepositorySummary>.Empty;
        }

        var connection = starred ? user.StarredRepositories : user.Repositories;

        if (connection is null)
        {
            return PagedResult<RepositorySummary>.Empty;
        }

        var items = new List<RepositorySummary>();

        if (starred)
        {
            foreach (var edge in connection.Edges ?? new List<StarredRepositoryEdge>())
            {
                if (edge.Node is not null)
                {
                    items.Add(ToSummary(edge.Node));
                }
            }
        }
        else
        {
            foreach (var node in connection.Nodes ?? new List<RepositoryNode>())
            {
                items.Add(ToSummary(node));
            }
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<RepositorySummary>(items, next, connection.TotalCount);
    }

    /// <summary>GitHub serves at most 100 nodes per page and refuses a first value below 1.</summary>
    private static int ClampPageSize(int requested) => Math.Clamp(requested, 1, MaxPageSize);

    private static UserProfile ToProfile(ProfileNode node, bool isViewer) =>
        new(
            node.Login ?? string.Empty,
            node.Name,
            node.Bio,
            node.Url,
            node.Repositories?.TotalCount ?? 0,
            node.Followers?.TotalCount ?? 0,
            node.Following?.TotalCount ?? 0,
            node.StarredRepositories?.TotalCount ?? 0,
            isViewer);

    private static RepositorySummary ToSummary(RepositoryNode node) =>
        new(
            node.DatabaseId ?? 0,
            node.Owner?.Login ?? string.Empty,
            node.Name ?? string.Empty,
            node.Description,
            node.IsPrivate,
            // An empty repository has no default branch, and GitHub answers null for it.
            node.DefaultBranchRef?.Name ?? string.Empty,
            node.PrimaryLanguage?.Name,
            node.StargazerCount,
            node.UpdatedAt);

    /// <summary>data.viewer for the signed-in account's own profile.</summary>
    internal sealed class ViewerProfileData
    {
        public ProfileNode? Viewer { get; set; }
    }

    /// <summary>data.user for any other account.</summary>
    internal sealed class UserProfileData
    {
        public ProfileNode? User { get; set; }
    }

    /// <summary>data.user for the two repository queries, where the user carries one connection.</summary>
    internal sealed class ProfileRepositoriesData
    {
        public ProfileRepositoriesNode? User { get; set; }
    }

    /// <summary>data.user, read only for the connection each query asks for.</summary>
    internal sealed class ProfileRepositoriesNode
    {
        public RepositoryConnection? Repositories { get; set; }

        public RepositoryConnection? StarredRepositories { get; set; }
    }

    /// <summary>One profile node: the account's own fields and the four counts.</summary>
    internal sealed class ProfileNode
    {
        public string? Login { get; set; }

        public string? Name { get; set; }

        public string? Bio { get; set; }

        public string? Url { get; set; }

        public CountNode? Repositories { get; set; }

        public CountNode? Followers { get; set; }

        public CountNode? Following { get; set; }

        public CountNode? StarredRepositories { get; set; }
    }

    /// <summary>Any connection read only for its total: the four counts above.</summary>
    internal sealed class CountNode
    {
        public int TotalCount { get; set; }
    }

    /// <summary>One repository connection, whether its rows arrive as nodes or as edges.</summary>
    internal sealed class RepositoryConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<RepositoryNode>? Nodes { get; set; }

        public List<StarredRepositoryEdge>? Edges { get; set; }
    }

    /// <summary>One edge of the starred connection: the repository, and when it was starred.</summary>
    internal sealed class StarredRepositoryEdge
    {
        public RepositoryNode? Node { get; set; }
    }

    /// <summary>One node of a repository connection.</summary>
    internal sealed class RepositoryNode
    {
        public long? DatabaseId { get; set; }

        public string? Name { get; set; }

        public OwnerNode? Owner { get; set; }

        public string? Description { get; set; }

        public bool IsPrivate { get; set; }

        public BranchRefNode? DefaultBranchRef { get; set; }

        public LanguageNode? PrimaryLanguage { get; set; }

        public int StargazerCount { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }
    }

    /// <summary>Repository.owner, read only for its login.</summary>
    internal sealed class OwnerNode
    {
        public string? Login { get; set; }
    }

    /// <summary>Repository.defaultBranchRef, read only for its name.</summary>
    internal sealed class BranchRefNode
    {
        public string? Name { get; set; }
    }

    /// <summary>Repository.primaryLanguage, read only for its name.</summary>
    internal sealed class LanguageNode
    {
        public string? Name { get; set; }
    }

    /// <summary>One page cursor pair.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }
}
