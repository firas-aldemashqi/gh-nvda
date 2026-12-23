using GhNvda.Contracts.Models;

namespace GhNvda.Services.Social;

/// <summary>
/// The starring, watching and following surface the two social screens read: the signed-in account's
/// relation to one repository, its relation to one user account, the four writes that change those
/// relations, and the repositories the account has starred.
///
/// Every write returns the state the server reports afterwards, not the state the app asked for. That
/// is the whole point of the return value: a toggle's row must announce what GitHub holds, so a write
/// that did not land the way it was asked for cannot leave the screen claiming it did.
///
/// It lives in the services layer, not in the frozen contracts: this work package owns the domain.
/// </summary>
public interface ISocialService
{
    /// <summary>
    /// The signed-in account's relation to one repository: its star, the star count, the watch reason
    /// and the owner account. Null when the repository is not visible to this account.
    /// </summary>
    Task<RepositoryEngagement?> GetRepositoryEngagementAsync(string owner, string name, CancellationToken ct);

    /// <summary>
    /// The signed-in account's relation to one user account. Null when the login is an organization or
    /// an account GitHub will not show, which is a state and not a failure.
    /// </summary>
    Task<UserEngagement?> GetUserEngagementAsync(string login, CancellationToken ct);

    /// <summary>
    /// Stars or unstars a repository and returns the state GitHub reports afterwards.
    /// <paramref name="current"/> is the state the screen is showing: it is the fallback when the write
    /// succeeds but the read-back fails, so the announced state stays true to the server either way.
    /// A failed write throws <see cref="GitHubException"/> and changes nothing.
    /// </summary>
    Task<RepositoryEngagement> SetStarAsync(
        string owner,
        string name,
        bool starred,
        RepositoryEngagement current,
        CancellationToken ct);

    /// <summary>
    /// Sets the watch reason of a repository and returns the state GitHub reports afterwards. The three
    /// reasons are GitHub's own: a subscription for all activity, a subscription that ignores the
    /// repository, and no subscription at all, which leaves participating and mentions only.
    /// </summary>
    Task<RepositoryEngagement> SetWatchAsync(
        string owner,
        string name,
        WatchReason reason,
        RepositoryEngagement current,
        CancellationToken ct);

    /// <summary>Follows or unfollows a user account and returns the state GitHub reports afterwards.</summary>
    Task<UserEngagement> SetFollowAsync(string login, bool following, UserEngagement current, CancellationToken ct);

    /// <summary>The repositories the signed-in account has starred, most recently starred first.</summary>
    Task<StarredPage> GetStarredRepositoriesAsync(PagedRequest request, CancellationToken ct);
}
