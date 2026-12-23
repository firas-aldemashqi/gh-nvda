namespace GhNvda.App.Screens.Issues;

/// <summary>
/// The parameter of a new-issue entry: which repository the issue will be created in. It carries the same
/// two values as <see cref="IssueListParameter"/>, but as its own type on purpose: the shell tells a list
/// entry from a form entry by what the parameter is, and the form must never be mistaken for the list it
/// was opened from.
/// </summary>
public sealed record IssueComposeParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
