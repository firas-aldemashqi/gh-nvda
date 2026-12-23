namespace GhNvda.App.Screens.Social;

/// <summary>
/// The parameter of a repository screen entry: which repository, by its two Latin parts.
/// It carries no branch and no issue, because the social screen is about the repository itself.
/// </summary>
public sealed record RepositoryParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
