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
    /// <summary>
    /// How much of a commit hash a row shows. Seven characters is what every Git interface shows and what
    /// a person can compare by ear; the full hash is still on the commit screen.
    /// </summary>
    private const int ShortShaLength = 7;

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

        return StateSentence(file.State, file.ByteSize);
    }

    /// <summary>
    /// The same sentence, from the two facts it needs. The blame screen reads a file through its own
    /// shape and says the same thing about it, so a binary file is worded one way in both screens.
    /// </summary>
    public static string StateSentence(CodeFileState state, long byteSize) => state switch
    {
        CodeFileState.Binary => Ar.Code.File.State.Binary,
        CodeFileState.TooLarge => Strings.Format(Ar.Code.File.State.TooLarge, SizeText.Format(byteSize)),
        CodeFileState.Empty => Ar.Code.File.State.Empty,
        _ => string.Empty,
    };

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

    /// <summary>The accessible name of one ref in the switch: what it is, then its own name.</summary>
    public static string DescribeRef(CodeRef reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        return reference.Kind == CodeRefKind.Tag
            ? Strings.Format(Ar.Code.Ref.Tag, Bidi.Isolate(reference.Name))
            : Strings.Format(Ar.Code.Ref.Branch, Bidi.Isolate(reference.Name));
    }

    /// <summary>How many branches and tags the switch holds, in one sentence.</summary>
    public static string RefCountLine(RefList refs)
    {
        ArgumentNullException.ThrowIfNull(refs);

        return Strings.Format(
            Ar.Code.Ref.Count,
            NumberText.Format(refs.BranchCount),
            NumberText.Format(refs.TagCount));
    }

    /// <summary>The sentence that says the switch could not read every ref, so a short list is not read as the whole.</summary>
    public static string RefTruncatedLine => Ar.Code.Ref.Truncated;

    /// <summary>
    /// A commit hash as a row shows it: the first seven characters, which is what every Git interface
    /// uses and what a reader can compare by ear. A shorter hash comes back whole.
    /// </summary>
    public static string ShortSha(string sha)
    {
        var value = sha ?? string.Empty;

        return Bidi.Isolate(value.Length > ShortShaLength ? value[..ShortShaLength] : value);
    }

    /// <summary>The accessible name of one commit row: its hash, its author, its time and its first line.</summary>
    public static string DescribeCommit(CommitSummary commit)
    {
        ArgumentNullException.ThrowIfNull(commit);

        // The hash, the login and the time are identifiers and are isolated; the first line of the
        // message is a sentence somebody wrote, in whatever language they wrote it, and isolating it would
        // force a direction on words that already have one.
        return Strings.Format(
            Ar.Code.Commits.Item.A11y,
            ShortSha(commit.Sha),
            Bidi.Isolate(commit.AuthorLogin),
            Bidi.Isolate(DateText.Format(commit.CommittedAt)),
            commit.Title);
    }

    /// <summary>The line that names the file a history list belongs to.</summary>
    public static string HistoryLine(string path) => Strings.Format(Ar.Code.History.Line, Bidi.Isolate(path));

    /// <summary>
    /// The accessible name of one blamed line: its number, the commit that last changed it, who wrote
    /// that commit and when, and then the line itself. The line's own text comes last so a reader hears
    /// where it is before hearing what it says.
    /// </summary>
    public static string DescribeBlameLine(BlameLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return Strings.Format(
            Ar.Code.Blame.Item.A11y,
            Bidi.Isolate(NumberText.Format(line.Number)),
            ShortSha(line.Sha),
            Bidi.Isolate(line.AuthorLogin),
            Bidi.Isolate(DateText.Format(line.CommittedAt)),
            Bidi.Isolate(line.Text));
    }

    /// <summary>The metadata block of the blame screen: where the file is, how big it is and how many lines it has.</summary>
    public static IReadOnlyList<string> BlameMetadataLines(BlameFile file)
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

        return lines;
    }

    /// <summary>The element id the commit list restores focus to for one commit.</summary>
    public static string CommitRowFocusId(string sha) => "commit:" + (sha ?? string.Empty);

    /// <summary>The element id the blame screen restores focus to for one line.</summary>
    public static string BlameLineFocusId(int lineNumber) => "line:" + NumberText.Format(lineNumber);

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
