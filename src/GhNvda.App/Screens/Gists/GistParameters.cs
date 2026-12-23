namespace GhNvda.App.Screens.Gists;

/// <summary>
/// The parameter of a gist entry: which gist. A gist belongs to the account, not to a repository, so its id is
/// the whole address.
/// </summary>
public sealed record GistDetailParameter(string GistId)
{
    /// <summary>True when the id is present, which every request needs.</summary>
    public bool IsComplete => !string.IsNullOrWhiteSpace(GistId);
}

/// <summary>
/// The parameter of the new-gist form. It carries nothing: a new gist belongs to the signed-in account, and
/// the form asks for everything else.
/// </summary>
public sealed record GistComposeParameter
{
    /// <summary>The one instance a caller passes, since there is nothing to choose.</summary>
    public static GistComposeParameter New { get; } = new();
}
