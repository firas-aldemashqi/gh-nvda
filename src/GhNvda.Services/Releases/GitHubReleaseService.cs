using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Releases;

/// <summary>
/// Releases, tags and one release, read through GraphQL.
///
/// Every field name below is from GitHub's published schema, not from memory:
///   Repository.releases(first, after, orderBy: ReleaseOrder{field: ReleaseOrderField, direction})
///   ReleaseOrderField is CREATED_AT or NAME
///   Repository.release(tagName) for one release
///   Release.databaseId, .tagName, .name, .isDraft, .isPrerelease, .isLatest, .publishedAt, .createdAt,
///   .author{login}, .description, .releaseAssets(first, after)
///   ReleaseAsset.name, .size (bytes), .downloadCount, .url (the API address of the file)
///   Repository.refs(refPrefix, first, after, orderBy: RefOrder{field: RefOrderField, direction})
///   RefOrderField is ALPHABETICAL or TAG_COMMIT_DATE ("Order refs by underlying commit date if the ref
///   prefix is refs/tags/"), Ref.name, Ref.target on Commit { oid committedDate }
/// https://docs.github.com/en/graphql/reference/objects#release
/// https://docs.github.com/en/graphql/reference/objects#releaseasset
/// https://docs.github.com/en/graphql/reference/objects#repository
/// https://docs.github.com/en/graphql/reference/objects#ref
/// https://docs.github.com/en/graphql/reference/enums#releaseorderfield
/// https://docs.github.com/en/graphql/reference/enums#reforderfield
///
/// Two things worth knowing about this shape:
///   isLatest comes from GitHub, not from comparing tags here. The app cannot know what GitHub calls
///   the latest release of a repository without asking it, and a guess would put the wrong word on the
///   row of a release the user is about to publish.
///   A tag is not a release. GitHub lets a repository carry tags with nothing published behind them, so
///   the tag query is separate and the screen says which tags carry no release.
/// </summary>
public sealed class GitHubReleaseService : IReleaseService
{
    /// <summary>The largest page GitHub serves in one connection request.</summary>
    private const int MaxPageSize = 100;

    /// <summary>How many files one request asks for. GitHub's ceiling for a connection.</summary>
    private const int AssetPageSize = 100;

    /// <summary>The fields of one release, shared by the list query and the one-release query.</summary>
    private const string ReleaseFields = @"
        databaseId
        tagName
        name
        isDraft
        isPrerelease
        isLatest
        publishedAt
        createdAt
        author { login }
        description
        releaseAssets(first: 100) {
          totalCount
          nodes { name size downloadCount url }
        }";

    private const string ReleasesQuery = @"
query RepositoryReleases($owner: String!, $name: String!, $first: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    releases(
      first: $first
      after: $after
      orderBy: { field: CREATED_AT, direction: DESC }
    ) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {" + ReleaseFields + @"
      }
    }
  }
}";

    private const string TagsQuery = @"
query RepositoryTags($owner: String!, $name: String!, $first: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    refs(
      refPrefix: ""refs/tags/""
      first: $first
      after: $after
      orderBy: { field: TAG_COMMIT_DATE, direction: DESC }
    ) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {
        name
        target { ... on Commit { oid committedDate } }
      }
    }
  }
}";

    private const string ReleaseQuery = @"
query RepositoryRelease($owner: String!, $name: String!, $tag: String!) {
  repository(owner: $owner, name: $name) {
    release(tagName: $tag) {" + ReleaseFields + @"
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubReleaseService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<ReleaseInfo>> GetReleasesAsync(
        string owner,
        string name,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(request);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = Math.Clamp(request.PageSize, 1, MaxPageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client.QueryAsync<RepositoryReleasesData>(ReleasesQuery, variables, ct).ConfigureAwait(false);
        var connection = data.Repository?.Releases;

        if (connection is null)
        {
            // No repository means nothing this account can see, which the screen shows as an empty list
            // rather than as a failure.
            return PagedResult<ReleaseInfo>.Empty;
        }

        var items = new List<ReleaseInfo>();

        foreach (var node in connection.Nodes ?? new List<ReleaseNode>())
        {
            items.Add(ToRelease(node));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<ReleaseInfo>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<PagedResult<TagInfo>> GetTagsAsync(
        string owner,
        string name,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(request);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = Math.Clamp(request.PageSize, 1, MaxPageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client.QueryAsync<RepositoryReleasesData>(TagsQuery, variables, ct).ConfigureAwait(false);
        var connection = data.Repository?.Refs;

        if (connection is null)
        {
            return PagedResult<TagInfo>.Empty;
        }

        var items = new List<TagInfo>();

        foreach (var node in connection.Nodes ?? new List<RefNode>())
        {
            if (string.IsNullOrWhiteSpace(node.Name))
            {
                continue;
            }

            items.Add(new TagInfo(node.Name!, node.Target?.Oid, node.Target?.CommittedDate));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<TagInfo>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<ReleaseInfo?> GetReleaseAsync(string owner, string name, string tagName, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["tag"] = tagName,
        };

        var data = await _client.QueryAsync<RepositoryReleasesData>(ReleaseQuery, variables, ct).ConfigureAwait(false);
        var release = data.Repository?.Release;

        // No repository, or no release under that tag this account can see: the screen says so instead
        // of showing an empty release.
        return release is null ? null : ToRelease(release);
    }

    private static ReleaseInfo ToRelease(ReleaseNode node)
    {
        var assets = new List<ReleaseAsset>();

        foreach (var asset in node.ReleaseAssets?.Nodes ?? new List<ReleaseAssetNode>())
        {
            if (string.IsNullOrWhiteSpace(asset.Name) || string.IsNullOrWhiteSpace(asset.Url))
            {
                continue;
            }

            assets.Add(new ReleaseAsset(asset.Name!, asset.Size, asset.DownloadCount, asset.Url!));
        }

        var total = node.ReleaseAssets?.TotalCount ?? assets.Count;

        return new ReleaseInfo(
            node.TagName ?? string.Empty,
            node.Name,
            node.IsDraft,
            node.IsPrerelease,
            node.IsLatest,
            node.PublishedAt,
            node.CreatedAt,
            node.Author?.Login ?? string.Empty,
            node.Description,
            assets,
            total > 0 ? total : assets.Count)
        {
            Id = node.DatabaseId ?? 0,
        };
    }

    /// <summary>data.repository, for all three queries: only the connection the query asked for is set.</summary>
    internal sealed class RepositoryReleasesData
    {
        public ReleaseRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository, with the three connections this service reads.</summary>
    internal sealed class ReleaseRepositoryNode
    {
        public ReleaseConnection? Releases { get; set; }

        public RefConnection? Refs { get; set; }

        public ReleaseNode? Release { get; set; }
    }

    /// <summary>The release connection: totalCount, pageInfo and nodes.</summary>
    internal sealed class ReleaseConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<ReleaseNode>? Nodes { get; set; }
    }

    /// <summary>One release, as the list and the detail screen read it.</summary>
    internal sealed class ReleaseNode
    {
        /// <summary>
        /// The release's database id, which is what the REST write endpoints take as release_id.
        /// https://docs.github.com/en/graphql/reference/objects#release
        /// </summary>
        public long? DatabaseId { get; set; }

        public string? TagName { get; set; }

        public string? Name { get; set; }

        public bool IsDraft { get; set; }

        public bool IsPrerelease { get; set; }

        public bool IsLatest { get; set; }

        public DateTimeOffset? PublishedAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public ActorNode? Author { get; set; }

        public string? Description { get; set; }

        public ReleaseAssetConnection? ReleaseAssets { get; set; }
    }

    /// <summary>Release.author, read only for the login.</summary>
    internal sealed class ActorNode
    {
        public string? Login { get; set; }
    }

    /// <summary>Release.releaseAssets, with the count and the page of files.</summary>
    internal sealed class ReleaseAssetConnection
    {
        public int TotalCount { get; set; }

        public List<ReleaseAssetNode>? Nodes { get; set; }
    }

    /// <summary>One file of a release.</summary>
    internal sealed class ReleaseAssetNode
    {
        public string? Name { get; set; }

        public long Size { get; set; }

        public int DownloadCount { get; set; }

        public string? Url { get; set; }
    }

    /// <summary>The tag connection: totalCount, pageInfo and nodes.</summary>
    internal sealed class RefConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<RefNode>? Nodes { get; set; }
    }

    /// <summary>One tag ref, with the commit it points at.</summary>
    internal sealed class RefNode
    {
        public string? Name { get; set; }

        public CommitTargetNode? Target { get; set; }
    }

    /// <summary>
    /// Ref.target, read as a commit. A tag can point at a tree or another tag, and the inline fragment
    /// leaves those fields null, which the screen reports as an unknown date instead of inventing one.
    /// </summary>
    internal sealed class CommitTargetNode
    {
        public string? Oid { get; set; }

        public DateTimeOffset? CommittedDate { get; set; }
    }

    /// <summary>One page cursor pair.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }
}
