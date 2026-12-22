namespace GhNvda.Contracts.Models;

/// <summary>
/// The GitHub account currently signed in on this machine.
/// One account at a time in this phase; the shape already allows a list of accounts later,
/// because nothing here assumes a single instance.
/// </summary>
public sealed record AccountInfo(
    string Login,
    string? DisplayName,
    string? AvatarUrl,
    int? RepositoryCount)
{
    /// <summary>
    /// What the top bar shows: the display name when GitHub has one, the login otherwise.
    /// Both are user data and are never translated.
    /// </summary>
    public string DisplayLabel => string.IsNullOrWhiteSpace(DisplayName) ? Login : DisplayName;
}
