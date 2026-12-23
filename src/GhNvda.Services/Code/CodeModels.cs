namespace GhNvda.Services.Code;

/// <summary>What one entry of a repository tree is. GitHub reports exactly these three.</summary>
public enum TreeEntryKind
{
    /// <summary>A folder. Entering it lists what it holds.</summary>
    Directory,

    /// <summary>A file. Entering it opens it read-only.</summary>
    File,

    /// <summary>Another repository recorded at this path, which this app does not open.</summary>
    Submodule,
}

/// <summary>
/// One row of a repository tree: its own name, its full path in the repository, and what it is.
/// The name and the path are GitHub's data and are never translated or reordered.
/// </summary>
public sealed record TreeEntry(string Name, string Path, TreeEntryKind Kind);

/// <summary>
/// One folder of a repository as the tree screen lists it, at one branch. <see cref="Path"/> is empty
/// for the root of the repository, which is the only place <see cref="ParentPath"/> is null.
/// </summary>
public sealed record RepositoryTree(
    string RepositoryFullName,
    string Branch,
    string Path,
    IReadOnlyList<TreeEntry> Entries)
{
    /// <summary>True when this is the repository's root rather than a folder inside it.</summary>
    public bool IsRoot => Path.Length == 0;

    /// <summary>The folder one level up, or null at the root.</summary>
    public string? ParentPath
    {
        get
        {
            if (IsRoot)
            {
                return null;
            }

            var cut = Path.LastIndexOf('/');
            return cut <= 0 ? string.Empty : Path[..cut];
        }
    }
}

/// <summary>What the app can show of one file. The state decides which of the two the screen reads.</summary>
public enum CodeFileState
{
    /// <summary>The file is text and its content is here.</summary>
    Text,

    /// <summary>GitHub reports the file as binary, so there is no text to read.</summary>
    Binary,

    /// <summary>The file is larger than the app displays, so the screen shows its size instead of its text.</summary>
    TooLarge,

    /// <summary>The file holds no text at all.</summary>
    Empty,
}

/// <summary>
/// One file at one branch, as the file screen reads it. <see cref="Text"/> is filled only when
/// <see cref="State"/> is <see cref="CodeFileState.Text"/>; every other state is described by its own
/// Arabic sentence, so a binary or oversized file is never shown as a wall of unreadable characters.
/// </summary>
public sealed record CodeFile(
    string RepositoryFullName,
    string Branch,
    string Path,
    long ByteSize,
    CodeFileState State,
    int LineCount,
    string Text,
    CommitSummary? LastCommit);

/// <summary>One commit as a line of context: its hash, its message, who wrote it and when.</summary>
public sealed record CommitSummary(string Sha, string Message, string AuthorLogin, DateTimeOffset CommittedAt)
{
    /// <summary>The first line of the commit message, which is what a row or a heading shows.</summary>
    public string Title
    {
        get
        {
            var cut = Message.IndexOfAny(new[] { '\r', '\n' });
            return cut < 0 ? Message : Message[..cut];
        }
    }
}

/// <summary>What happened to one file in a commit, in GitHub's own vocabulary.</summary>
public enum CommitFileStatus
{
    /// <summary>The file is new in this commit.</summary>
    Added,

    /// <summary>The file existed and changed.</summary>
    Modified,

    /// <summary>The file is gone in this commit.</summary>
    Removed,

    /// <summary>The file moved to a new path.</summary>
    Renamed,

    /// <summary>A status this app has no word for, shown as a change without naming it.</summary>
    Other,
}

/// <summary>
/// One file of a commit: its path, what happened to it, how many lines it gained and lost, and the
/// unified diff GitHub reports for it. <see cref="Patch"/> is null when GitHub does not send one, which
/// it does for binary files and for diffs it considers too large.
/// </summary>
public sealed record ChangedFile(
    string Path,
    CommitFileStatus Status,
    int Additions,
    int Deletions,
    string? Patch);

/// <summary>
/// One commit with its changed files. <see cref="Additions"/> and <see cref="Deletions"/> are the
/// totals GitHub reports for the whole commit, not the sum the screen recomputes.
/// </summary>
public sealed record CommitDetail(
    string RepositoryFullName,
    string Sha,
    string Message,
    string AuthorLogin,
    DateTimeOffset CommittedAt,
    int Additions,
    int Deletions,
    IReadOnlyList<ChangedFile> Files);
