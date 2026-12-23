using System.Text;
using GhNvda.Contracts.Formatting;

namespace GhNvda.Services.Code;

/// <summary>Why a commit is not possible yet, in the order the review screen checks it.</summary>
public enum CommitReadiness
{
    /// <summary>Nothing was changed, so there is nothing to commit.</summary>
    NoChange,

    /// <summary>The text grew past the size the app will send.</summary>
    ContentTooLarge,

    /// <summary>The diff has not been put in front of the reader yet.</summary>
    DiffNotSeen,

    /// <summary>No commit message was written.</summary>
    MessageMissing,

    /// <summary>The commit message is longer than GitHub-friendly text should be.</summary>
    MessageTooLong,

    /// <summary>Everything the commit needs is present.</summary>
    Ready,
}

/// <summary>
/// One editing session: the file as it was read, the text as the user has it now, and the record of
/// whether the diff of exactly this text was put in front of them.
///
/// This type is the safety property of the whole feature in one place. A commit is allowed only when
/// <see cref="Readiness"/> answers <see cref="CommitReadiness.Ready"/>, and that answer requires three
/// separate facts: the text differs from the file on the branch, the diff of this text has been shown
/// (<see cref="MarkDiffSeen"/>), and a usable message exists. Editing again after a review cancels the
/// review by itself, because the reviewed text is remembered and compared.
///
/// Line endings are the one place where the editor and the file can disagree without the reader having
/// changed anything: a WPF text field stores a line break as CRLF whatever it was given. So the
/// comparison, the diff and the reviewed text all work on normalized line breaks, and the text that is
/// sent carries the file's own convention back, which means opening a file and committing nothing
/// changes nothing.
/// </summary>
public sealed class FileEditDraft
{
    private readonly FileDraft _original;
    private string? _reviewedText;

    /// <summary>Starts a session on the text that was read from the branch.</summary>
    public FileEditDraft(FileDraft original)
    {
        ArgumentNullException.ThrowIfNull(original);

        _original = original;
        Text = original.Text;
    }

    /// <summary>The file as it was read, with the branch and the blob hash the commit will carry.</summary>
    public FileDraft Original => _original;

    /// <summary>The text as the editor holds it now. The screen keeps this in step with the editor.</summary>
    public string Text { get; set; }

    /// <summary>True when the text differs from the file on the branch, line endings aside.</summary>
    public bool IsModified =>
        !string.Equals(Normalize(Text), Normalize(_original.Text), StringComparison.Ordinal);

    /// <summary>The number of lines the edited text has, for the position line and the metadata block.</summary>
    public int LineCount => LineDiff.SplitLines(Text).Count;

    /// <summary>True once the review step showed the diff of the text that is in the editor right now.</summary>
    public bool DiffSeen => _reviewedText is not null && string.Equals(_reviewedText, Normalize(Text), StringComparison.Ordinal);

    /// <summary>Records that the reader was shown the diff of exactly this text.</summary>
    public void MarkDiffSeen() => _reviewedText = Normalize(Text);

    /// <summary>
    /// Puts the text back to the file on the branch and forgets the review, because the diff that was
    /// shown no longer describes what would be committed.
    /// </summary>
    public void Restore()
    {
        Text = _original.Text;
        _reviewedText = null;
    }

    /// <summary>The diff of the edit, as the review pane renders it.</summary>
    public IReadOnlyList<DiffLine> BuildDiff() => LineDiff.Between(_original.Text, Text);

    /// <summary>How many lines the edit adds and removes.</summary>
    public (int Added, int Removed) Counts() => DiffFormatter.Counts(BuildDiff());

    /// <summary>
    /// The text as it will be sent: normalized line breaks, then the file's own convention put back, so a
    /// file that used CRLF keeps CRLF and a file that used LF keeps LF.
    /// </summary>
    public string TextForCommit()
    {
        var normalized = Normalize(Text);

        return UsesCrlf(_original.Text) ? normalized.Replace("\n", "\r\n", StringComparison.Ordinal) : normalized;
    }

    /// <summary>The size of the text as it will be sent, in bytes of UTF-8.</summary>
    public int ByteCount() => Encoding.UTF8.GetByteCount(TextForCommit());

    /// <summary>
    /// Whether a commit can be made now, and if not, the first thing missing. The order matters: a
    /// change that is too large is refused before the reader is asked to review a diff that cannot be
    /// sent, and the message is checked only after the diff was seen.
    /// </summary>
    public CommitReadiness Readiness(string? message)
    {
        if (!IsModified)
        {
            return CommitReadiness.NoChange;
        }

        if (ByteCount() > GitHubCodeEditService.MaxEditableBytes)
        {
            return CommitReadiness.ContentTooLarge;
        }

        if (!DiffSeen)
        {
            return CommitReadiness.DiffNotSeen;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return CommitReadiness.MessageMissing;
        }

        return message.Trim().Length > GitHubCodeEditService.MaxMessageLength
            ? CommitReadiness.MessageTooLong
            : CommitReadiness.Ready;
    }

    /// <summary>One text with every line break as a single LF, which is how two texts are compared.</summary>
    public static string Normalize(string? text) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>True when a text writes its line breaks as CRLF, which is the convention it will keep.</summary>
    private static bool UsesCrlf(string text)
    {
        var crlf = 0;

        for (var index = 0; index < text.Length - 1; index++)
        {
            if (text[index] == '\r' && text[index + 1] == '\n')
            {
                crlf++;
            }
        }

        if (crlf == 0)
        {
            return false;
        }

        var total = 0;

        foreach (var character in text)
        {
            if (character == '\n')
            {
                total++;
            }
        }

        return crlf * 2 >= total;
    }
}
