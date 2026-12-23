namespace GhNvda.App.Screens.Organizations;

/// <summary>
/// The parameter of one organization's entry: which organization, by login. It is its own type so the
/// shell can tell an organization's own screen from any other detail entry.
/// </summary>
public sealed record OrganizationParameter(string Login);
