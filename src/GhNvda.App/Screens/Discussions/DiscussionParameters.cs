namespace GhNvda.App.Screens.Discussions;

/// <summary>
/// The parameter of a discussion list entry: which repository the list belongs to.
/// </summary>
public sealed record DiscussionListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>
/// The parameter of a discussion entry: which discussion, in which repository. The number is the one GitHub
/// gives a discussion inside its repository, which is what the address and the query both take.
/// </summary>
public sealed record DiscussionDetailParameter(string Owner, string Name, int Number)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of the new-discussion form: which repository it starts a discussion in.</summary>
public sealed record DiscussionComposeParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
