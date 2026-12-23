using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Code;

/// <summary>
/// Every Arabic sentence the editing and review steps show, built in one place so it can be tested
/// without a window and so the two steps never word the same fact differently.
///
/// The rule is the same one the read-only code screens follow: a path, a branch, a file name, a commit
/// hash and a line count are data. None of them is translated or reversed, so each enters an Arabic
/// sentence through <see cref="Bidi.Isolate"/>, and the sentence itself is catalog text.
/// </summary>
public static class CodeEditText
{
    /// <summary>The heading of the editing step: the file's own name, kept in its own order.</summary>
    public static string Heading(string path) => Bidi.Isolate(FileName(path));

    /// <summary>The last segment of a path, exactly as GitHub writes it.</summary>
    public static string FileName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var cut = path.LastIndexOf('/');

        return cut < 0 ? path : path[(cut + 1)..];
    }

    /// <summary>
    /// The metadata block of the editing step: where the file is, which branch the edit belongs to, how
    /// big it is and how many lines it has. One line per fact, so a reader can step through them.
    /// </summary>
    public static IReadOnlyList<string> DraftMetadataLines(FileDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return new List<string>
        {
            Label(Ar.Code.File.Path, Bidi.Isolate(draft.Path)),
            Label(Ar.Code.File.Branch, Bidi.Isolate(draft.Branch)),
            Label(Ar.Code.File.Size, SizeText.Format(draft.ByteSize)),
            Label(Ar.Code.File.Lines, NumberText.Format(draft.LineCount)),
        };
    }

    /// <summary>Where the caret is, as the position field shows it.</summary>
    public static string PositionLine(int line, int column) =>
        Strings.Format(
            Ar.Code.Edit.PositionLine,
            NumberText.Format(Math.Max(line, 1)),
            NumberText.Format(Math.Max(column, 1)));

    /// <summary>Where the caret is, as one short announcement, so a line change can be spoken alone.</summary>
    public static string PositionAnnouncement(int line) =>
        Strings.Format(Ar.Code.Edit.PositionAnnounce, NumberText.Format(Math.Max(line, 1)));

    /// <summary>Whether the text in the editor still matches the file on the branch.</summary>
    public static string ModifiedLine(bool modified) =>
        modified ? Ar.Code.Edit.Modified.Yes : Ar.Code.Edit.Modified.No;

    /// <summary>
    /// The summary block of the review step: the file, the branch the commit lands on, the line counts
    /// of the diff, and one sentence saying that the commit is also the push.
    /// </summary>
    public static IReadOnlyList<string> ReviewSummaryLines(FileEditDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var (added, removed) = draft.Counts();

        return new List<string>
        {
            Label(Ar.Code.File.Path, Bidi.Isolate(draft.Original.Path)),
            Label(Ar.Code.File.Branch, Bidi.Isolate(draft.Original.Branch)),
            Label(Ar.Code.Commit.Added, NumberText.Format(added)),
            Label(Ar.Code.Commit.Removed, NumberText.Format(removed)),
            Strings.Format(Ar.Code.Review.Target, Bidi.Isolate(draft.Original.Branch)),
        };
    }

    /// <summary>The counts of the diff as one line, for the announcement that opens the review step.</summary>
    public static string CountsLine(FileEditDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var (added, removed) = draft.Counts();

        return Strings.Format(
            Ar.Code.Review.Counts,
            NumberText.Format(added),
            NumberText.Format(removed));
    }

    /// <summary>What a finished commit says: the branch it landed on and the hash that proves it.</summary>
    public static string Committed(FileCommitResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return Strings.Format(
            Ar.Code.Review.Committed,
            Bidi.Isolate(result.Branch),
            Bidi.Isolate(result.Sha));
    }

    /// <summary>
    /// Why a file cannot be edited, in one Arabic sentence. A file the app cannot read whole is refused
    /// rather than opened as half a file, which is the same rule the read-only screen follows.
    /// </summary>
    public static string NotEditable(FileDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return draft.State switch
        {
            CodeFileState.Binary => Ar.Code.Edit.Error.Binary,
            CodeFileState.TooLarge => Strings.Format(
                Ar.Code.Edit.Error.TooLarge,
                SizeText.Format(GitHubCodeEditService.MaxEditableBytes)),
            _ => string.Empty,
        };
    }

    /// <summary>The sentence that says what still blocks the commit, or nothing when nothing does.</summary>
    public static string ReadinessSentence(CommitReadiness readiness) => readiness switch
    {
        CommitReadiness.NoChange => Ar.Code.Edit.NoChange,
        CommitReadiness.ContentTooLarge => Strings.Format(
            Ar.Code.Edit.Error.TooLarge,
            SizeText.Format(GitHubCodeEditService.MaxEditableBytes)),
        CommitReadiness.DiffNotSeen => Ar.Code.Review.Error.Diff,
        CommitReadiness.MessageMissing => Ar.Code.Review.Error.Message,
        CommitReadiness.MessageTooLong => Strings.Format(
            Ar.Code.Review.Error.MessageLength,
            NumberText.Format(GitHubCodeEditService.MaxMessageLength)),
        _ => string.Empty,
    };

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
