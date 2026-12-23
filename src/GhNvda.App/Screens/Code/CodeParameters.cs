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

/// <summary>
/// The parameter of an editing session: which file, in which repository, at which branch. The screen
/// reads the file again when it opens, so the text and the blob hash it commits against are the ones
/// GitHub has now rather than the ones a list loaded earlier.
/// </summary>
public sealed record CodeEditParameter(string Owner, string Name, string Path, string Branch)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>
/// The parameter of a commit list: which repository, at which branch, and, when the list is one file's
/// history, which path it is the history of. A null path lists the branch's own commits, newest first.
/// </summary>
public sealed record CommitListParameter(string Owner, string Name, string Branch, string? Path)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;

    /// <summary>True when this list is one file's history rather than the branch's commits.</summary>
    public bool IsHistory => !string.IsNullOrEmpty(Path);
}

/// <summary>The parameter of a blame screen: which file, in which repository, at which branch.</summary>
public sealed record BlameParameter(string Owner, string Name, string Path, string Branch)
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

    /// <summary>One file being edited, hosted in the detail region.</summary>
    public const string Edit = ScreenIds.CodeEdit;

    /// <summary>A branch's commits, or one file's history, hosted in the detail region.</summary>
    public const string Commits = ScreenIds.CodeCommits;

    /// <summary>One file's blame, hosted in the detail region.</summary>
    public const string Blame = ScreenIds.CodeBlame;
}
