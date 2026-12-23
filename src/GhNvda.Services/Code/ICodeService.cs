using GhNvda.Contracts.Models;

namespace GhNvda.Services.Code;

/// <summary>
/// The code surface the two code screens read: one folder of a repository at one branch, one file, and
/// one commit with its changed files and their diffs.
/// It lives in the services layer, not in the frozen contracts: this work package owns the domain, and
/// nothing here changes a shape another package already depends on.
/// </summary>
public interface ICodeService
{
    /// <summary>
    /// One folder of a repository at one branch. Null when the path is not a folder this account can
    /// see, which the screen says in Arabic instead of showing an empty list.
    /// </summary>
    Task<RepositoryTree?> GetTreeAsync(string owner, string name, string branch, string path, CancellationToken ct);

    /// <summary>
    /// One file at one branch, with its text or the reason there is none. Null when the path is not a
    /// file this account can see.
    /// </summary>
    Task<CodeFile?> GetFileAsync(string owner, string name, string branch, string path, CancellationToken ct);

    /// <summary>One commit with its changed files and the diff GitHub reports for each of them.</summary>
    Task<CommitDetail?> GetCommitAsync(string owner, string name, string sha, CancellationToken ct);

    /// <summary>
    /// Every branch and tag of one repository, for the switch at the top of the tree. Null when the
    /// repository is not one this account can see, which the screen says in Arabic instead of showing an
    /// empty list as if the repository had no refs.
    /// </summary>
    Task<RefList?> GetRefsAsync(string owner, string name, CancellationToken ct);

    /// <summary>
    /// One page of commits, newest first. <paramref name="path"/> narrows it to the commits that touched
    /// one file, which is that file's history; null lists the commits of the whole branch.
    /// </summary>
    Task<PagedResult<CommitSummary>> GetCommitsAsync(
        string owner,
        string name,
        string branch,
        string? path,
        PagedRequest request,
        CancellationToken ct);

    /// <summary>
    /// One file's blame at one ref: every line with the commit that last changed it. Null when the path is
    /// not a file this account can see at that ref.
    /// </summary>
    Task<BlameFile?> GetBlameAsync(string owner, string name, string branch, string path, CancellationToken ct);
}
