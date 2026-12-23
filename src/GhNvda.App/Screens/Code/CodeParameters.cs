using GhNvda.App.Shell;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// The parameter of a code tree entry: which repository, which folder, and which branch when it is
/// already known. A null branch means the screen resolves the repository's default branch itself, which
/// it only has to do the first time: every step inside the tree carries the branch it was opened at, so
/// drilling into a folder costs one request and not two.
/// </summary>
public sealed record CodePathParameter(string Owner, string Name, string Path, string? Branch)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;

    /// <summary>The root of the repository at its default branch, before the branch is known.</summary>
    public static CodePathParameter Root(string owner, string name) => new(owner, name, string.Empty, null);
}

/// <summary>The parameter of a file entry: which file, in which repository, at which branch.</summary>
public sealed record CodeFileParameter(string Owner, string Name, string Path, string Branch)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of a commit entry: which commit, in which repository.</summary>
public sealed record CommitParameter(string Owner, string Name, string Sha)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The screen ids the code screens are built under.</summary>
public static class CodeScreenIds
{
    /// <summary>The tree of one repository, hosted in the list region.</summary>
    public const string Tree = ScreenIds.CodeTree;

    /// <summary>One file, hosted in the detail region.</summary>
    public const string File = ScreenIds.CodeFile;

    /// <summary>One commit with its changed files and diff, hosted in the detail region.</summary>
    public const string Commit = ScreenIds.Commit;
}
