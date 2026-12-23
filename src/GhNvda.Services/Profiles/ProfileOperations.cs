using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Profiles;

/// <summary>
/// The operation ids the profile screen logs under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// The ids themselves are the contracts' constants, so the screen and the shell cannot name the same
/// operation two different ways.
/// </summary>
public static class ProfileOperations
{
    /// <summary>Loading one profile.</summary>
    public const string Profile = LogOperations.Profile;

    /// <summary>Loading one page of a profile's repository list.</summary>
    public const string Repositories = LogOperations.ProfileRepos;
}
