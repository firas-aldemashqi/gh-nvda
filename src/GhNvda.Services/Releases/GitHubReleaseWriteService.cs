using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Releases;

/// <summary>
/// Creating, editing and deleting a release, through the three REST endpoints GitHub documents for
/// them. They are REST and not GraphQL on purpose: GitHub's GraphQL schema has mutations for
/// discussions and issues, but publishing a release with its assets is documented on the REST side,
/// and a second way to do the same write is a second thing to keep correct.
///
///   POST   /repos/{owner}/{repo}/releases            create, with tag_name, name, body, draft, prerelease
///   PATCH  /repos/{owner}/{repo}/releases/{id}       edit the same fields
///   DELETE /repos/{owner}/{repo}/releases/{id}       delete, answering 204 with no body
///
/// https://docs.github.com/en/rest/releases/releases#create-a-release
/// https://docs.github.com/en/rest/releases/releases#update-a-release
/// https://docs.github.com/en/rest/releases/releases#delete-a-release
///
/// The writes go through the one API client, so they are never retried (a retried POST can publish the
/// same release twice) and their failures arrive already classified. The reply is mapped back into
/// <see cref="ReleaseInfo"/> so the screens read one release shape whether it came from GraphQL or from
/// a write.
/// </summary>
public sealed class GitHubReleaseWriteService : IReleaseWriteService
{
    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubReleaseWriteService(IGitHubClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
    }

    /// <inheritdoc />
    public async Task<ReleaseInfo> CreateAsync(
        string owner,
        string name,
        NewReleaseDraft draft,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.TagName);

        var tag = draft.TagName.Trim();

        var payload = new ReleasePayload
        {
            TagName = tag,
            Name = Trimmed(draft.Name),
            Body = string.IsNullOrWhiteSpace(draft.Body) ? null : draft.Body,
            Draft = draft.IsDraft,
            Prerelease = draft.IsPrerelease,
        };

        var reply = await _client
            .SendAsync<ReleaseReply>(HttpMethod.Post, ReleasesPath(owner, name), payload, ct)
            .ConfigureAwait(false);

        return reply.ToRelease(tag);
    }

    /// <inheritdoc />
    public async Task<ReleaseInfo> UpdateAsync(
        string owner,
        string name,
        long releaseId,
        ReleaseChanges changes,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(releaseId);
        ArgumentNullException.ThrowIfNull(changes);

        // The tag is left out of the body on purpose: the update endpoint would accept it, and moving a
        // tag people already link to is not something a form should do by accident.
        var payload = new ReleasePayload
        {
            Name = Trimmed(changes.Name),
            Body = string.IsNullOrWhiteSpace(changes.Body) ? null : changes.Body,
            Draft = changes.IsDraft,
            Prerelease = changes.IsPrerelease,
        };

        var reply = await _client
            .SendAsync<ReleaseReply>(HttpMethod.Patch, ReleasePath(owner, name, releaseId), payload, ct)
            .ConfigureAwait(false);

        return reply.ToRelease(string.Empty);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string owner, string name, long releaseId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(releaseId);

        // 204 carries no body, and the client answers an empty body with a default value instead of a
        // deserialization failure, so nothing is read from the reply.
        _ = await _client
            .SendAsync<object>(HttpMethod.Delete, ReleasePath(owner, name, releaseId), null, ct)
            .ConfigureAwait(false);
    }

    private static string ReleasesPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/releases";

    private static string ReleasePath(string owner, string name, long releaseId) =>
        ReleasesPath(owner, name) + "/" + releaseId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// The body both write endpoints take. <c>tag_name</c> is left null on an edit, and the client omits
    /// a null member rather than sending <c>null</c> for it.
    /// </summary>
    internal sealed class ReleasePayload
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }
    }
}

/// <summary>
/// One release as the REST endpoints answer it, mapped to the shape the screens already read.
/// <c>isLatest</c> is not in this reply: the flag is GitHub's own decision and only the GraphQL query
/// asks for it, so a release read from a write carries false here and the detail screen re-reads the
/// release before it says anything about which one is latest.
/// </summary>
internal sealed class ReleaseReply
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("tag_name")]
    public string? TagName { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("body")]
    public string? Body { get; set; }

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("published_at")]
    public DateTimeOffset? PublishedAt { get; set; }

    [JsonPropertyName("created_at")]
    public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("author")]
    public ReleaseAuthorReply? Author { get; set; }

    [JsonPropertyName("assets")]
    public List<ReleaseAssetReply>? Assets { get; set; }

    /// <summary>
    /// Maps the reply to the release the app shows. <paramref name="fallbackTag"/> is the tag the caller
    /// asked for, used only when the reply omits it, so a screen never shows an empty tag.
    /// </summary>
    public ReleaseInfo ToRelease(string fallbackTag)
    {
        var assets = new List<ReleaseAsset>();

        foreach (var asset in Assets ?? new List<ReleaseAssetReply>())
        {
            if (string.IsNullOrWhiteSpace(asset.Name) || string.IsNullOrWhiteSpace(asset.Url))
            {
                continue;
            }

            assets.Add(new ReleaseAsset(asset.Name!, asset.Size, asset.DownloadCount, asset.Url!));
        }

        return new ReleaseInfo(
            string.IsNullOrWhiteSpace(TagName) ? fallbackTag : TagName!,
            Name,
            Draft,
            Prerelease,
            false,
            PublishedAt,
            CreatedAt,
            Author?.Login ?? string.Empty,
            Body,
            assets,
            assets.Count)
        {
            Id = this.Id,
        };
    }
}

/// <summary>Release.author, read only for the login.</summary>
internal sealed class ReleaseAuthorReply
{
    [JsonPropertyName("login")]
    public string? Login { get; set; }
}

/// <summary>One file of a release, as the REST reply carries it.</summary>
internal sealed class ReleaseAssetReply
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("download_count")]
    public int DownloadCount { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }
}
