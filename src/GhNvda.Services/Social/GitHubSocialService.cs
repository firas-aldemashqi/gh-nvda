using System.Net.Http;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Social;

/// <summary>
/// Starring, watching and following, read through GraphQL and written through REST.
///
/// Why it is split that way: the three relations are already on the objects the app reads, so one
/// GraphQL query answers "is it starred, how many stars, what is the watch reason, is the owner a user"
/// without a request per question, and the writes are the REST endpoints GitHub documents for them.
///
/// Every field and address below is quoted from GitHub's own documentation, not from memory:
///   Repository.viewerHasStarred, Repository.stargazerCount, Repository.viewerSubscription
///   https://docs.github.com/en/graphql/reference/objects#repository
///   User.viewerIsFollowing, User.followers, User.following, User.starredRepositories
///   https://docs.github.com/en/graphql/reference/objects#user
///   SubscriptionState (IGNORED, SUBSCRIBED, UNSUBSCRIBED)
///   https://docs.github.com/en/graphql/reference/enums#subscriptionstate
///   StarOrder / StarOrderField (STARRED_AT) and StarredRepositoryEdge.starredAt
///   https://docs.github.com/en/graphql/reference/input-objects#starorder
///   https://docs.github.com/en/graphql/reference/objects#starredrepositoryedge
///   PUT and DELETE /user/starred/{owner}/{repo}
///   https://docs.github.com/en/rest/activity/starring
///   PUT, GET and DELETE /repos/{owner}/{repo}/subscription
///   https://docs.github.com/en/rest/activity/watching
///   PUT and DELETE /user/following/{username}
///   https://docs.github.com/en/rest/users/followers
///
/// Two rules the writes follow. A write is never retried: the API client refuses to repeat one, because
/// a repeated write is the kind of defect that leaves a user with two of something. And a write is
/// followed by a read of the state the server now reports, so the screen announces GitHub's answer
/// rather than the app's intention; when that read-back fails, the answer the write itself confirmed is
/// used, applied to the state the screen was showing.
/// </summary>
public sealed class GitHubSocialService : ISocialService
{
    /// <summary>The largest page GitHub serves in one connection request.</summary>
    private const int MaxPageSize = 100;

    /// <summary>
    /// One repository's relation to the signed-in account, plus who owns it. <c>__typename</c> is what
    /// tells a user account from an organization: only a user can be followed.
    /// </summary>
    private const string EngagementQuery = @"
query RepositoryEngagement($owner: String!, $name: String!) {
  viewer { login }
  repository(owner: $owner, name: $name) {
    name
    owner {
      __typename
      login
    }
    viewerHasStarred
    stargazerCount
    viewerSubscription
  }
}";

    /// <summary>One user account's follow relation to the signed-in account, with both counts.</summary>
    private const string UserQuery = @"
query UserEngagement($login: String!) {
  user(login: $login) {
    login
    viewerIsFollowing
    followers { totalCount }
    following { totalCount }
  }
}";

    /// <summary>
    /// The starred repositories of the signed-in account, most recently starred first. Edges are read
    /// rather than nodes because the edge carries <c>starredAt</c>, the one fact the repository itself
    /// does not hold.
    /// </summary>
    private const string StarredQuery = @"
query StarredRepositories($first: Int!, $after: String) {
  viewer {
    starredRepositories(first: $first, after: $after, orderBy: { field: STARRED_AT, direction: DESC }) {
      totalCount
      isOverLimit
      pageInfo { hasNextPage endCursor }
      edges {
        starredAt
        node {
          databaseId
          name
          owner { login }
          description
          isPrivate
          stargazerCount
        }
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubSocialService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<RepositoryEngagement?> GetRepositoryEngagementAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
        };

        var data = await _client.QueryAsync<EngagementData>(EngagementQuery, variables, ct).ConfigureAwait(false);

        return data.Repository is null
            ? null
            : ToEngagement(owner, name, data.Viewer?.Login, data.Repository);
    }

    /// <inheritdoc />
    public async Task<UserEngagement?> GetUserEngagementAsync(string login, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);

        var variables = new Dictionary<string, object?>
        {
            ["login"] = login,
        };

        var data = await _client.QueryAsync<UserData>(UserQuery, variables, ct).ConfigureAwait(false);

        return data.User is null
            ? null
            : new UserEngagement(
                data.User.Login ?? login,
                data.User.ViewerIsFollowing,
                data.User.Followers?.TotalCount ?? 0,
                data.User.Following?.TotalCount ?? 0);
    }

    /// <inheritdoc />
    public async Task<StarredPage> GetStarredRepositoriesAsync(PagedRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var variables = new Dictionary<string, object?>
        {
            ["first"] = Math.Clamp(request.PageSize, 1, MaxPageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client.QueryAsync<StarredData>(StarredQuery, variables, ct).ConfigureAwait(false);
        var connection = data.Viewer?.StarredRepositories;

        if (connection is null)
        {
            return new StarredPage(Array.Empty<StarredRepository>(), null, 0, false);
        }

        var items = new List<StarredRepository>();

        foreach (var edge in connection.Edges ?? new List<StarredEdgeNode>())
        {
            if (edge.Node is { } node)
            {
                items.Add(ToStarred(edge.StarredAt, node));
            }
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new StarredPage(items, next, connection.TotalCount, connection.IsOverLimit);
    }

    /// <inheritdoc />
    public async Task<RepositoryEngagement> SetStarAsync(
        string owner,
        string name,
        bool starred,
        RepositoryEngagement current,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(current);

        // No body: GitHub asks for a zero Content-Length on both of these endpoints, which is what a
        // request with no content sends. https://docs.github.com/en/rest/activity/starring
        await _client
            .SendAsync<object?>(starred ? HttpMethod.Put : HttpMethod.Delete, StarredPath(owner, name), null, ct)
            .ConfigureAwait(false);

        // The write answered with a success status, so the star is now what was asked for; the count
        // moves by one. That is the fallback if the read-back below cannot reach GitHub.
        var confirmed = current with
        {
            Starred = starred,
            StarCount = Math.Max(0, current.StarCount + (starred ? 1 : -1)),
        };

        return await ReadBackAsync(owner, name, confirmed, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<RepositoryEngagement> SetWatchAsync(
        string owner,
        string name,
        WatchReason reason,
        RepositoryEngagement current,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(current);

        var path = SubscriptionPath(owner, name);

        switch (reason)
        {
            case WatchReason.AllActivity:
                await _client
                    .SendAsync<object?>(HttpMethod.Put, path, new SubscriptionBody(true, false), ct)
                    .ConfigureAwait(false);
                break;

            case WatchReason.Ignore:
                await _client
                    .SendAsync<object?>(HttpMethod.Put, path, new SubscriptionBody(false, true), ct)
                    .ConfigureAwait(false);
                break;

            case WatchReason.Participating:
                // The documented way to stop watching is to delete the subscription: with none, GitHub
                // notifies only what the account participates in or is mentioned in.
                await _client.SendAsync<object?>(HttpMethod.Delete, path, null, ct).ConfigureAwait(false);
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(reason),
                    reason,
                    "Unknown is not a watch reason this app can write.");
        }

        return await ReadBackAsync(owner, name, current with { Watch = reason }, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UserEngagement> SetFollowAsync(
        string login,
        bool following,
        UserEngagement current,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentNullException.ThrowIfNull(current);

        await _client
            .SendAsync<object?>(following ? HttpMethod.Put : HttpMethod.Delete, FollowingPath(login), null, ct)
            .ConfigureAwait(false);

        var confirmed = current with
        {
            Following = following,
            Followers = Math.Max(0, current.Followers + (following ? 1 : -1)),
        };

        try
        {
            var state = await GetUserEngagementAsync(login, ct).ConfigureAwait(false);
            return state ?? confirmed;
        }
        catch (GitHubException)
        {
            // The write itself succeeded, so the confirmed state is what GitHub holds; a failed read
            // must not turn a landed toggle into a reported failure.
            return confirmed;
        }
    }

    /// <summary>
    /// Reads the engagement again after a write. GitHub clears the conditional cache on every write, so
    /// this is a fresh read; if it fails, the state the write confirmed is returned instead of an error,
    /// because the toggle did land and the screen must announce the truth rather than a failure.
    /// </summary>
    private async Task<RepositoryEngagement> ReadBackAsync(
        string owner,
        string name,
        RepositoryEngagement confirmed,
        CancellationToken ct)
    {
        try
        {
            var state = await GetRepositoryEngagementAsync(owner, name, ct).ConfigureAwait(false);
            return state ?? confirmed;
        }
        catch (GitHubException)
        {
            return confirmed;
        }
    }

    private static RepositoryEngagement ToEngagement(
        string owner,
        string name,
        string? viewerLogin,
        RepositoryNode repository) =>
        new(
            owner,
            name,
            viewerLogin ?? string.Empty,
            repository.ViewerHasStarred,
            repository.StargazerCount,
            MapWatch(repository.ViewerSubscription),
            MapKind(repository.Owner?.Typename),
            repository.Owner?.Login ?? owner);

    /// <summary>
    /// GitHub's three subscription states as the three reasons the screen offers. A null state is the
    /// default GitHub applies when there is no subscription record, which is participating and mentions.
    /// </summary>
    private static WatchReason MapWatch(string? state) => (state ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "SUBSCRIBED" => WatchReason.AllActivity,
        "IGNORED" => WatchReason.Ignore,
        "UNSUBSCRIBED" => WatchReason.Participating,
        "" => WatchReason.Participating,
        _ => WatchReason.Unknown,
    };

    private static AccountKind MapKind(string? typename) => typename switch
    {
        "User" => AccountKind.User,
        "Organization" => AccountKind.Organization,
        _ => AccountKind.Unknown,
    };

    private static StarredRepository ToStarred(DateTimeOffset? starredAt, StarredRepositoryNode node) =>
        new(
            node.DatabaseId ?? 0,
            node.Owner?.Login ?? string.Empty,
            node.Name ?? string.Empty,
            node.Description,
            node.IsPrivate,
            node.StargazerCount,
            starredAt);

    private static string StarredPath(string owner, string name) =>
        "user/starred/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name);

    private static string SubscriptionPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/subscription";

    private static string FollowingPath(string login) => "user/following/" + Uri.EscapeDataString(login);

    /// <summary>data.viewer and data.repository of the engagement query.</summary>
    internal sealed class EngagementData
    {
        public ViewerNode? Viewer { get; set; }

        public RepositoryNode? Repository { get; set; }
    }

    /// <summary>data.viewer, read only for the login of the signed-in account.</summary>
    internal sealed class ViewerNode
    {
        public string? Login { get; set; }

        public StarredConnection? StarredRepositories { get; set; }
    }

    /// <summary>data.repository of the engagement query.</summary>
    internal sealed class RepositoryNode
    {
        public string? Name { get; set; }

        public OwnerNode? Owner { get; set; }

        public bool ViewerHasStarred { get; set; }

        public int StargazerCount { get; set; }

        public string? ViewerSubscription { get; set; }
    }

    /// <summary>Repository.owner, read for its login and for what kind of account it is.</summary>
    internal sealed class OwnerNode
    {
        [JsonPropertyName("__typename")]
        public string? Typename { get; set; }

        public string? Login { get; set; }
    }

    /// <summary>data.user of the user query.</summary>
    internal sealed class UserData
    {
        public UserNode? User { get; set; }
    }

    /// <summary>One user account with its follow relation and its two counts.</summary>
    internal sealed class UserNode
    {
        public string? Login { get; set; }

        public bool ViewerIsFollowing { get; set; }

        public CountNode? Followers { get; set; }

        public CountNode? Following { get; set; }
    }

    /// <summary>A connection read only for its total count.</summary>
    internal sealed class CountNode
    {
        public int TotalCount { get; set; }
    }

    /// <summary>data.viewer of the starred query.</summary>
    internal sealed class StarredData
    {
        public ViewerNode? Viewer { get; set; }
    }

    /// <summary>data.viewer.starredRepositories.</summary>
    internal sealed class StarredConnection
    {
        public int TotalCount { get; set; }

        public bool IsOverLimit { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<StarredEdgeNode>? Edges { get; set; }
    }

    /// <summary>One edge of the starred connection: when the star was added, and the repository.</summary>
    internal sealed class StarredEdgeNode
    {
        public DateTimeOffset? StarredAt { get; set; }

        public StarredRepositoryNode? Node { get; set; }
    }

    /// <summary>The repository fields a starred row reads.</summary>
    internal sealed class StarredRepositoryNode
    {
        public long? DatabaseId { get; set; }

        public string? Name { get; set; }

        public OwnerNode? Owner { get; set; }

        public string? Description { get; set; }

        public bool IsPrivate { get; set; }

        public int StargazerCount { get; set; }
    }

    /// <summary>One page cursor pair.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }

    /// <summary>
    /// The body of the subscription write: the two flags GitHub documents, in the lower-case names the
    /// API reads. The client serializes with the property names as written, so they are stated here.
    /// </summary>
    private sealed record SubscriptionBody(
        [property: JsonPropertyName("subscribed")] bool Subscribed,
        [property: JsonPropertyName("ignored")] bool Ignored);
}
