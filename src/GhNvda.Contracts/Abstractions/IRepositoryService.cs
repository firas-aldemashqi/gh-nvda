using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// The repository surface the shell needs today: the list, and one repository by name.
/// Owned by WP3; that work package may add members, and may not remove or rename the two below.
/// </summary>
public interface IRepositoryService
{
    /// <summary>The repositories the signed-in account can see, newest activity first.</summary>
    Task<PagedResult<RepositorySummary>> GetMyRepositoriesAsync(PagedRequest request, CancellationToken ct);

    /// <summary>One repository, or null when it is not visible to this account.</summary>
    Task<RepositorySummary?> GetRepositoryAsync(string owner, string name, CancellationToken ct);
}
