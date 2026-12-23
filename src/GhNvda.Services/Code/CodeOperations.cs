using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Code;

/// <summary>
/// The operation ids the code screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class CodeOperations
{
    /// <summary>Loading one folder of a repository.</summary>
    public const string Tree = LogOperations.CodeTree;

    /// <summary>Loading one file.</summary>
    public const string File = LogOperations.CodeFile;

    /// <summary>Loading one commit with its diff.</summary>
    public const string Commit = LogOperations.Commit;

    /// <summary>Loading the branches and tags the tree can be switched to.</summary>
    public const string Refs = LogOperations.CodeRefs;

    /// <summary>Loading one page of commits, of a branch or of one file's history.</summary>
    public const string Commits = LogOperations.CodeCommits;

    /// <summary>Loading one file's blame.</summary>
    public const string Blame = LogOperations.CodeBlame;
}
