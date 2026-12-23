namespace GhNvda.Services.Releases;

/// <summary>
/// One file attached to a release: what it is called, how big it is, how often it has been downloaded
/// and where the app fetches it from.
/// <paramref name="ApiUrl"/> is GitHub's own address for the asset, not the browser page, because the
/// API address is the one that answers with the file itself when the request asks for
/// <c>application/octet-stream</c>, and it is the one that works for a private repository.
/// https://docs.github.com/en/rest/releases/assets#get-a-release-asset
/// </summary>
public sealed record ReleaseAsset(string Name, long SizeInBytes, int DownloadCount, string ApiUrl);

/// <summary>
/// One release of a repository, with the facts the screen states about it: the tag it was cut from, the
/// name it was given, whether GitHub calls it the latest, a draft or a pre-release, when it was
/// published, who published it, its notes, and its files.
/// <paramref name="AssetTotalCount"/> is what GitHub reports for the release, which can be more than
/// <paramref name="Assets"/> holds when a release carries more files than one request asks for.
/// </summary>
public sealed record ReleaseInfo(
    string TagName,
    string? Name,
    bool IsDraft,
    bool IsPrerelease,
    bool IsLatest,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    string AuthorLogin,
    string? Description,
    IReadOnlyList<ReleaseAsset> Assets,
    int AssetTotalCount)
{
    /// <summary>
    /// GitHub's numeric id for this release. Editing it, deleting it and uploading a file to it are all
    /// addressed by this id, because the tag is a label people read and the id is the release itself.
    /// A release read through GraphQL carries <c>databaseId</c> here; a release GitHub answered a write
    /// with carries its own id. Zero means the caller has no id, which is the case for a tag that
    /// carries no published release.
    /// </summary>
    public long Id { get; init; }

    /// <summary>The name to show: the release's own name, or its tag when it was published without one.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? TagName : Name!;
}

/// <summary>
/// One tag of a repository. A tag is not a release: a repository can tag a commit without publishing
/// anything, which is why the screen lists tags separately and says which of them carries no release.
/// </summary>
public sealed record TagInfo(string Name, string? CommitSha, DateTimeOffset? CommittedAt);
