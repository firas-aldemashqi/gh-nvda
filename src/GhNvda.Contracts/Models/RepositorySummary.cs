namespace GhNvda.Contracts.Models;

/// <summary>
/// One row of the repository list. Only the fields the list and the repository switcher read.
/// </summary>
public sealed record RepositorySummary(
    long Id,
    string OwnerLogin,
    string Name,
    string? Description,
    bool IsPrivate,
    string DefaultBranch,
    string? PrimaryLanguage,
    int StarCount,
    DateTimeOffset UpdatedAt)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => OwnerLogin + "/" + Name;
}
