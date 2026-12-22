namespace GhNvda.Contracts.Models;

/// <summary>
/// One row of the release list.
/// </summary>
public sealed record ReleaseSummary(
    string TagName,
    string? Name,
    bool IsDraft,
    bool IsPrerelease,
    DateTimeOffset? PublishedAt,
    string AuthorLogin,
    int AssetCount);
