namespace GhNvda.App.Screens.Wiki;

/// <summary>The parameter of the wiki entry: which repository's wiki the screen reads.</summary>
public sealed record WikiParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;

    /// <summary>The page the screen opens on: GitHub's own name for a wiki's first page.</summary>
    public const string DefaultPage = "Home";
}
