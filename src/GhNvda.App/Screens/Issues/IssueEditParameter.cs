namespace GhNvda.App.Screens.Issues;

/// <summary>
/// The parameter of an issue-edit entry: which issue, in which repository. It is its own type on purpose,
/// the same way <see cref="IssueComposeParameter"/> is: the shell tells one detail entry from another by
/// what the parameter is, and the edit form must never be mistaken for the read-only detail it was opened
/// from.
/// </summary>
public sealed record IssueEditParameter(string Owner, string Name, int Number)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
