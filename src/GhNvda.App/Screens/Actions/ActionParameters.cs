using GhNvda.App.Shell;

namespace GhNvda.App.Screens.Actions;

/// <summary>The parameter of the run list: which repository's workflow runs it shows.</summary>
public sealed record ActionRunListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of one run: which run, in which repository.</summary>
public sealed record ActionRunParameter(string Owner, string Name, long RunId)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
