namespace GhNvda.App.Screens.Projects;

/// <summary>
/// The parameter of a project list entry: which repository's projects the list shows.
/// </summary>
public sealed record ProjectListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>
/// The parameter of a project entry: which project, in which repository. <see cref="ProjectId"/> is GitHub's
/// node id for the project, which is what the items query is addressed by: a project's number is unique per
/// owner, not per repository, so the number alone would not name one project.
/// </summary>
public sealed record ProjectDetailParameter(string Owner, string Name, string ProjectId, string Title)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
