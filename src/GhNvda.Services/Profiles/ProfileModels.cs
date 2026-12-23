namespace GhNvda.Services.Profiles;

/// <summary>
/// One profile as the profile screen shows it: what the person calls themselves, what they wrote about
/// themselves, and the four counts GitHub reports. Every value here is GitHub's data and is never
/// translated, reordered or shortened; the Arabic around it is built in <see cref="ProfileText"/>.
/// </summary>
public sealed record UserProfile(
    string Login,
    string? Name,
    string? Bio,
    string? Url,
    int RepositoryCount,
    int FollowerCount,
    int FollowingCount,
    int StarredCount,
    bool IsViewer)
{
    /// <summary>True when GitHub holds a display name for this account.</summary>
    public bool HasName => !string.IsNullOrWhiteSpace(Name);

    /// <summary>True when the account has written a bio.</summary>
    public bool HasBio => !string.IsNullOrWhiteSpace(Bio);

    /// <summary>The name GitHub itself would show: the display name when there is one, the login otherwise.</summary>
    public string DisplayLabel => HasName ? Name! : Login;
}

/// <summary>
/// Which of a profile's two repository lists the screen is showing. The two are different GitHub
/// connections (the repositories the account owns, and the ones it has starred), so the screen asks for
/// one or the other rather than filtering one list.
/// </summary>
public enum ProfileScope
{
    /// <summary>The repositories the account owns.</summary>
    Owned,

    /// <summary>The repositories the account has starred.</summary>
    Starred,
}
