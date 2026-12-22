using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// Where the access token lives. Owned by WP1, which implements it with Windows DPAPI (or the
/// Windows credential manager) and nothing else. No implementation may write a token to a log,
/// a settings file, or a temporary file.
/// </summary>
public interface ITokenStore
{
    /// <summary>Reads the stored token for one account, or null when there is none.</summary>
    Task<StoredToken?> LoadAsync(string accountId);

    /// <summary>Saves or replaces the token for its account.</summary>
    Task SaveAsync(StoredToken token);

    /// <summary>Removes the token for one account. Removing a missing token is not an error.</summary>
    Task DeleteAsync(string accountId);
}
