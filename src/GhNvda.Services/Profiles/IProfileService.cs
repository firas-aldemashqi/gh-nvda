using GhNvda.Contracts.Models;

namespace GhNvda.Services.Profiles;

/// <summary>
/// The profile surface: one account's profile, and the two repository lists a profile shows.
/// This interface lives in the services layer, not in the frozen contracts, like the issue and code
/// domains: the profile is a domain of its own and nothing in <c>src/GhNvda.Contracts</c> needs a new
/// shape for it.
/// </summary>
public interface IProfileService
{
    /// <summary>
    /// One profile. A null or blank <paramref name="login"/> asks for the signed-in account, which is
    /// the only case GitHub's own <c>viewer</c> answers; any other value is looked up by login and comes
    /// back null when no such account exists or it is not visible to this token.
    /// </summary>
    Task<UserProfile?> GetProfileAsync(string? login, CancellationToken ct);

    /// <summary>
    /// One page of the repositories the account owns, newest activity first. A login is required: the
    /// screen always has one once the profile itself has loaded, even for the signed-in account.
    /// </summary>
    Task<PagedResult<RepositorySummary>> GetOwnedRepositoriesAsync(string login, PagedRequest request, CancellationToken ct);

    /// <summary>One page of the repositories the account has starred, most recently starred first.</summary>
    Task<PagedResult<RepositorySummary>> GetStarredRepositoriesAsync(string login, PagedRequest request, CancellationToken ct);
}
