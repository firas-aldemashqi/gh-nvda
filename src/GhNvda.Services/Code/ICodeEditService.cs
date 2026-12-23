namespace GhNvda.Services.Code;

/// <summary>
/// The write side of the code surface: opening one file with everything a commit needs, and committing
/// its new text to the branch it was read from.
///
/// It is a separate interface from <see cref="ICodeService"/> on purpose. Every screen that only reads
/// holds <see cref="ICodeService"/>, which has no way to write anything at all, so a read-only screen
/// cannot become a write by a mistake in the screen: the method it would need does not exist on the
/// interface it was given.
/// </summary>
public interface ICodeEditService
{
    /// <summary>
    /// One file, read fresh, with its text, its size and the blob hash GitHub will check on the write.
    /// Null when the path is not a file this account can see.
    /// </summary>
    Task<FileDraft?> OpenAsync(string owner, string name, string branch, string path, CancellationToken ct);

    /// <summary>
    /// Replaces one file's text on one branch. On GitHub a commit to a branch is the push, so this one
    /// call both commits and publishes; there is no second step to forget.
    /// Null when GitHub answered without a commit.
    /// </summary>
    Task<FileCommitResult?> CommitAsync(FileCommitRequest request, CancellationToken ct);

    /// <summary>
    /// Creates a branch from another branch's current commit, through the git refs API. Returns null when
    /// the source branch could not be read, so a caller never creates a branch on top of nothing.
    /// </summary>
    Task<CreatedBranch?> CreateBranchAsync(string owner, string name, string branch, string source, CancellationToken ct);
}

/// <summary>
/// The operation ids the editing step logs under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class CodeEditOperations
{
    /// <summary>Opening one file for editing: the read that carries its text and its blob hash.</summary>
    public const string Open = GhNvda.Contracts.Localization.LogOperations.CodeEditOpen;

    /// <summary>Committing one file's new text to a branch.</summary>
    public const string Commit = GhNvda.Contracts.Localization.LogOperations.CodeCommit;
}
