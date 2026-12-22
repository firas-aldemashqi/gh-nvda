using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Repositories;

/// <summary>
/// The repository surface, read through GraphQL. One query asks for exactly the fields the list shows,
/// which is the point of GraphQL here: no over-fetching on a slow connection, and one round trip per
/// page instead of one per row.
///
/// Every field name below is from GitHub's schema, not from memory:
///   Repository.databaseId, .name, .owner, .description, .isPrivate, .defaultBranchRef, .primaryLanguage,
///   .stargazerCount, .updatedAt
///   https://docs.github.com/en/graphql/reference/objects#repository
///   User.repositories(first, after, affiliations, orderBy) and RepositoryOrderField
///   https://docs.github.com/en/graphql/reference/objects#user
///   https://docs.github.com/en/graphql/reference/enums#repositoryorderfield
///   PageInfo.hasNextPage, .endCursor
///   https://docs.github.com/en/graphql/reference/objects#pageinfo
/// </summary>
public sealed class GitHubRepositoryService : IRepositoryService
{
    /// <summary>The largest page GitHub serves in one connection request.</summary>
    private const int MaxPageSize = 100;

    /// <summary>The fields both repository queries return, so the list and one repository cannot drift.</summary>
    private const string RepositoryFields = @"
        databaseId
        name
        owner { login }
        description
        isPrivate
        defaultBranchRef { name }
        primaryLanguage { name }
        stargazerCount
        updatedAt";

    private const string ViewerRepositoriesQuery = @"
query ViewerRepositories($first: Int!, $after: String) {
  viewer {
    repositories(
      first: $first
      after: $after
      affiliations: [OWNER, COLLABORATOR, ORGANIZATION_MEMBER]
      orderBy: { field: UPDATED_AT, direction: DESC }
    ) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {" + RepositoryFields + @"
      }
    }
  }
}";

    private const string RepositoryQuery = @"
query Repository($owner: String!, $name: String!) {
  repository(owner: $owner, name: $name) {" + RepositoryFields + @"
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubRepositoryService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<RepositorySummary>> GetMyRepositoriesAsync(PagedRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var variables = new Dictionary<string, object?>
        {
            ["first"] = ClampPageSize(request.PageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client.QueryAsync<ViewerRepositoriesData>(ViewerRepositoriesQuery, variables, ct).ConfigureAwait(false);
        var connection = data.Viewer?.Repositories;

        if (connection is null)
        {
            return PagedResult<RepositorySummary>.Empty;
        }

        var items = new List<RepositorySummary>();

        foreach (var node in connection.Nodes ?? new List<RepositoryNode>())
        {
            items.Add(ToSummary(node));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<RepositorySummary>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<RepositorySummary?> GetRepositoryAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
        };

        var data = await _client.QueryAsync<RepositoryData>(RepositoryQuery, variables, ct).ConfigureAwait(false);

        return data.Repository is null ? null : ToSummary(data.Repository);
    }

    /// <summary>GitHub serves at most 100 nodes per page and refuses a first value below 1.</summary>
    private static int ClampPageSize(int requested) => Math.Clamp(requested, 1, MaxPageSize);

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

    /// <summary>The viewer's repository connection: data.viewer.repositories.</summary>
    internal sealed class ViewerRepositoriesData
    {
        public ViewerNode? Viewer { get; set; }
    }

    /// <summary>data.viewer.</summary>
    internal sealed class ViewerNode
    {
        public RepositoryConnection? Repositories { get; set; }
    }

    /// <summary>data.viewer.repositories.</summary>
    internal sealed class RepositoryConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<RepositoryNode>? Nodes { get; set; }
    }

    /// <summary>data.repository.</summary>
    internal sealed class RepositoryData
    {
        public RepositoryNode? Repository { get; set; }
    }

    /// <summary>One node of the repository connection.</summary>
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
