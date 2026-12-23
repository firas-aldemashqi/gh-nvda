namespace GhNvda.App.Screens.Security;

/// <summary>
/// The parameter of a security entry: which repository the alerts belong to. Security alerts are always
/// scoped to one repository, so this is the same pair every repository section carries.
/// </summary>
public sealed record SecurityParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
