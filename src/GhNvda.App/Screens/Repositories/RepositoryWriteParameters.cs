namespace GhNvda.App.Screens.Repositories;

/// <summary>
/// Which repository the settings screen and the collaborators screen act on. One parameter for both,
/// because both are opened from the same row and both say the same repository name at the top.
/// </summary>
public sealed record RepositorySettingsParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
