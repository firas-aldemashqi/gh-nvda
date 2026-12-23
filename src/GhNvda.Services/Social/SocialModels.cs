using GhNvda.Contracts.Models;

namespace GhNvda.Services.Social;

/// <summary>
/// Why GitHub sends a repository's notifications, in the three answers the API can give.
/// GitHub's own names are SUBSCRIBED, IGNORED and UNSUBSCRIBED, and its documentation defines them as
/// all activity, never notified, and notified only when participating or mentioned:
/// https://docs.github.com/en/graphql/reference/enums#subscriptionstate
/// </summary>
public enum WatchReason
{
    /// <summary>No subscription: GitHub notifies only conversations the account takes part in or is mentioned in.</summary>
    Participating,

    /// <summary>Subscribed: every conversation in the repository is notified.</summary>
    AllActivity,

    /// <summary>Ignored: the repository is never notified.</summary>
    Ignore,

    /// <summary>A state this app has no word for, shown as an unknown reason instead of a raw token.</summary>
    Unknown,
}

/// <summary>What kind of account owns a repository. Only a user account can be followed.</summary>
public enum AccountKind
{
    /// <summary>A user account, which the app can follow and unfollow.</summary>
    User,

    /// <summary>An organization, which has no follow relation of its own.</summary>
    Organization,

    /// <summary>A kind GitHub did not name, treated as one the app cannot follow.</summary>
    Unknown,
}

/// <summary>
/// Everything one repository screen shows about the signed-in account's relation to a repository: the
/// star, the star count, the watch reason, and what the owner account is. <see cref="ViewerLogin"/> is
/// the signed-in account, which is what tells the screen whether the owner is the reader themselves.
/// </summary>
public sealed record RepositoryEngagement(
    string Owner,
    string Name,
    string ViewerLogin,
    bool Starred,
    int StarCount,
    WatchReason Watch,
    AccountKind OwnerKind,
    string OwnerLogin)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;

    /// <summary>True when the repository belongs to the signed-in account, which cannot be followed.</summary>
    public bool IsOwnRepository =>
        OwnerLogin.Length > 0 && string.Equals(OwnerLogin, ViewerLogin, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the owner is a user account other than the reader's own.</summary>
    public bool CanFollow => OwnerKind == AccountKind.User && !IsOwnRepository;
}

/// <summary>
/// What one user account's follow relation to the signed-in account is: whether the reader follows it,
/// and the two counts GitHub reports. A login that is an organization, or does not exist, has no such
/// record and is read as null.
/// </summary>
public sealed record UserEngagement(string Login, bool Following, int Followers, int FollowingCount);

/// <summary>
/// One row of the starred repositories list: the repository, and when the star was added. The star date
/// is what GitHub sorts the list by, so it is the one fact a reader cannot get from the repository itself.
/// </summary>
public sealed record StarredRepository(
    long Id,
    string OwnerLogin,
    string Name,
    string? Description,
    bool IsPrivate,
    int StarCount,
    DateTimeOffset? StarredAt)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => OwnerLogin + "/" + Name;
}

/// <summary>
/// One page of the starred repositories list. <see cref="TruncatedByGitHub"/> is GitHub's own
/// <c>isOverLimit</c> flag: it says the account has more stars than the connection will return, so the
/// screen tells the reader the list stops early instead of letting them believe they have seen all of
/// them.
/// </summary>
public sealed record StarredPage(
    IReadOnlyList<StarredRepository> Items,
    string? NextCursor,
    int TotalCount,
    bool TruncatedByGitHub)
{
    /// <summary>The page in the shape the paging state appends.</summary>
    public PagedResult<StarredRepository> AsPage() => new(Items, NextCursor, TotalCount);
}
