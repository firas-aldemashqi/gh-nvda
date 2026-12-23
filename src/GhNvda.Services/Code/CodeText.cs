using System.Text;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Code;

/// <summary>
/// Every Arabic sentence the code screens show, built in one place so it can be tested without a window
/// and so the tree, the file screen and the commit screen never word the same fact differently.
///
/// The rule that shapes all of it: a path, a branch, a file name and a commit hash are GitHub's data.
/// They are never translated and never reversed, so each one is wrapped by <see cref="Bidi.Isolate"/>
/// before it enters an Arabic sentence, and the sentence itself is catalog text with no exceptions.
/// </summary>
public static class CodeText
{
    /// <summary>The accessible name of one row of the tree: what the entry is, then its own name.</summary>
    public static string DescribeEntry(TreeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var name = Bidi.Isolate(entry.Name);

        return entry.Kind switch
        {
            TreeEntryKind.Directory => Strings.Format(Ar.Code.Tree.Item.Directory, name),
            TreeEntryKind.Submodule => Strings.Format(Ar.Code.Tree.Item.Submodule, name),
            _ => Strings.Format(Ar.Code.Tree.Item.File, name),
        };
    }

    /// <summary>The line that names the folder the tree screen is showing, or the repository root.</summary>
    public static string PathLine(RepositoryTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);

        return Strings.Format(Ar.Code.Tree.Path, tree.IsRoot ? Ar.Code.Tree.Root : Bidi.Isolate(tree.Path));
    }

    /// <summary>The line that names the repository a screen belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Code.Tree.Repository, Bidi.Isolate(fullName));

    /// <summary>The element id the tree screen restores focus to for one entry.</summary>
    public static string FocusId(string path) => "path:" + path;

    /// <summary>The element id the file screen reports for itself, so a back step lands on it again.</summary>
    public static string FileFocusId(string path) => "file:" + path;

    /// <summary>The element id the commit screen restores focus to for one changed file.</summary>
    public static string CommitFocusId(int zeroBasedIndex) => "file:" + NumberText.Format(zeroBasedIndex);

    /// <summary>
    /// The metadata block of the file screen: path, branch, size, line count and the last commit that
    /// touched the file. One line per fact, so a reader can step through them.
    /// </summary>
    public static IReadOnlyList<string> FileMetadataLines(CodeFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        var lines = new List<string>
        {
            Label(Ar.Code.File.Path, Bidi.Isolate(file.Path)),
            Label(Ar.Code.File.Branch, Bidi.Isolate(file.Branch)),
            Label(Ar.Code.File.Size, SizeText.Format(file.ByteSize)),
        };

        if (file.State == CodeFileState.Text)
        {
            lines.Add(Label(Ar.Code.File.Lines, NumberText.Format(file.LineCount)));
        }

        lines.Add(file.LastCommit is { } commit
            ? Strings.Format(
                Ar.Code.File.LastCommit,
                Bidi.Isolate(commit.Sha),
                Bidi.Isolate(commit.AuthorLogin),
                Bidi.Isolate(DateText.Format(commit.CommittedAt)))
            : Ar.Code.File.NoCommit);

        return lines;
    }

    /// <summary>The sentence the file screen shows instead of the text when there is no text to show.</summary>
    public static string FileStateSentence(CodeFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return file.State switch
        {
            CodeFileState.Binary => Ar.Code.File.State.Binary,
            CodeFileState.TooLarge => Strings.Format(Ar.Code.File.State.TooLarge, SizeText.Format(file.ByteSize)),
            CodeFileState.Empty => Ar.Code.File.State.Empty,
            _ => string.Empty,
        };
    }

    /// <summary>The accessible name of one changed file in a commit.</summary>
    public static string DescribeChangedFile(ChangedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return Strings.Format(
            Ar.Code.Commit.File.A11y,
            Bidi.Isolate(file.Path),
            StatusName(file.Status),
            NumberText.Format(file.Additions),
            NumberText.Format(file.Deletions));
    }

    /// <summary>What happened to a file, in the one Arabic word the catalog fixes for it.</summary>
    public static string StatusName(CommitFileStatus status) => status switch
    {
        CommitFileStatus.Added => Ar.Code.Commit.Status.Added,
        CommitFileStatus.Modified => Ar.Code.Commit.Status.Modified,
        CommitFileStatus.Removed => Ar.Code.Commit.Status.Removed,
        CommitFileStatus.Renamed => Ar.Code.Commit.Status.Renamed,
        _ => Ar.Code.Commit.Status.Unknown,
    };

    /// <summary>The heading of a commit: the first line of its message, or a plain word when it has none.</summary>
    public static string CommitTitle(CommitDetail commit)
    {
        ArgumentNullException.ThrowIfNull(commit);

        var title = commit.Message.Length == 0
            ? string.Empty
            : new CommitSummary(commit.Sha, commit.Message, commit.AuthorLogin, commit.CommittedAt).Title;

        return title.Length == 0 ? Ar.Common.None : Bidi.Isolate(title);
    }

    /// <summary>The metadata block of the commit screen: hash, author, time and the line counts.</summary>
    public static IReadOnlyList<string> CommitMetadataLines(CommitDetail commit)
    {
        ArgumentNullException.ThrowIfNull(commit);

        return new List<string>
        {
            Label(Ar.Code.Commit.Sha, Bidi.Isolate(commit.Sha)),
            Label(Ar.Code.Commit.Author, Bidi.Isolate(commit.AuthorLogin)),
            Label(Ar.Code.Commit.Date, Bidi.Isolate(DateText.Format(commit.CommittedAt))),
            Label(Ar.Code.Commit.Added, NumberText.Format(commit.Additions)),
            Label(Ar.Code.Commit.Removed, NumberText.Format(commit.Deletions)),
            Label(Ar.Code.Commit.Files, Strings.Format(Ar.Code.Commit.File.Count, NumberText.Format(commit.Files.Count))),
        };
    }

    /// <summary>
    /// One file's unified diff, in the shape <c>DiffFormatter</c> reads: the two file lines, then the
    /// hunks GitHub reported. An empty string means GitHub sent no patch for this file, which the screen
    /// says in Arabic rather than showing an empty pane.
    /// </summary>
    public static string UnifiedDiff(ChangedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (string.IsNullOrWhiteSpace(file.Patch))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        builder.Append("--- a/").Append(file.Path).Append('\n');
        builder.Append("+++ b/").Append(file.Path).Append('\n');
        builder.Append(file.Patch);

        return builder.ToString();
    }

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
