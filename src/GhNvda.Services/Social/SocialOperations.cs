using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Social;

/// <summary>
/// The operation ids the social screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class SocialOperations
{
    /// <summary>Reading the signed-in account's relation to one repository and its owner.</summary>
    public const string Engagement = LogOperations.SocialEngagement;

    /// <summary>Starring or unstarring one repository.</summary>
    public const string Star = LogOperations.SocialStar;

    /// <summary>Changing the watch reason of one repository.</summary>
    public const string Watch = LogOperations.SocialWatch;

    /// <summary>Following or unfollowing one user account.</summary>
    public const string Follow = LogOperations.SocialFollow;

    /// <summary>Loading the list of starred repositories.</summary>
    public const string StarredList = LogOperations.SocialStarred;
}
