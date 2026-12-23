namespace GhNvda.Services.Code;

/// <summary>
/// One file as it stood the moment it was opened for editing: its text, its size, what kind of content
/// it holds, and the blob hash GitHub requires before it accepts a replacement.
///
/// The blob hash is the whole reason this type exists beside <see cref="CodeFile"/>. GitHub's contents
/// endpoint refuses a write whose <c>sha</c> no longer matches the file on the branch, so carrying the
/// hash from the same read that produced the text is what makes a concurrent change on GitHub a
/// reported conflict instead of a silent overwrite.
/// </summary>
public sealed record FileDraft(
    string RepositoryFullName,
    string Branch,
    string Path,
    string BlobSha,
    long ByteSize,
    CodeFileState State,
    int LineCount,
    string Text)
{
    /// <summary>
    /// True when the editor may show this file: only a file GitHub returned as complete text can be
    /// edited, because a binary file or a file past the app's limit cannot be read back safely.
    /// </summary>
    public bool IsEditable => State == CodeFileState.Text && BlobSha.Length > 0;
}

/// <summary>
/// One request to replace a file's text on one branch. Every value here comes from the draft the user
/// actually read and edited: the branch and the blob hash are the ones the text was read from, so the
/// commit cannot land on a different branch or on top of a version the user never saw.
/// </summary>
public sealed record FileCommitRequest(
    string Owner,
    string Name,
    string Path,
    string Branch,
    string BlobSha,
    string Content,
    string Message)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>
/// What GitHub answered to a successful commit: the new commit's hash, the branch it landed on, the
/// path it touched, the message it stored and when. The hash is what the screen reads back to the user,
/// so a commit is never reported as done without the identifier that proves it exists.
/// </summary>
public sealed record FileCommitResult(
    string Sha,
    string Branch,
    string Path,
    string Message,
    DateTimeOffset CommittedAt);

/// <summary>What creating a branch produced: its name and the commit it points at.</summary>
public sealed record CreatedBranch(string Branch, string Sha);
