using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Gists;

/// <summary>
/// Every Arabic sentence a gist screen shows, built in one place so it can be tested without a window and so
/// the list, the one gist and the two forms never word the same fact differently.
/// </summary>
public static class GistText
{
    /// <summary>The title line of one gist row: its description, or the name of its first file when it has none.</summary>
    public static string RowTitle(GistSummary gist)
    {
        ArgumentNullException.ThrowIfNull(gist);

        return string.IsNullOrWhiteSpace(gist.Description)
            ? Ar.Gist.List.Item.NoDescription
            : gist.Description;
    }

    /// <summary>The count of files as a short Arabic phrase.</summary>
    public static string FileCount(int count) => Strings.Format(Ar.Gist.List.Item.Files, NumberText.Format(count));

    /// <summary>The accessible name of one gist row.</summary>
    public static string DescribeRow(GistSummary gist)
    {
        ArgumentNullException.ThrowIfNull(gist);

        return Strings.Format(
            Ar.Gist.List.Item.A11y,
            Bidi.Isolate(gist.Id),
            Bidi.Isolate(RowTitle(gist)),
            NumberText.Format(gist.FileCount),
            Visibility(gist.Public),
            Strings.Format(Ar.Gist.List.Item.Updated, Bidi.Isolate(DateText.Format(gist.UpdatedAt))));
    }

    /// <summary>Whether a gist is public or secret, in one Arabic word. GitHub's own word for the second is secret.</summary>
    public static string Visibility(bool isPublic) => isPublic ? Ar.Gist.List.Item.Public : Ar.Gist.List.Item.Secret;

    /// <summary>The badges one gist row carries: whether it is public, and how many files it holds.</summary>
    public static IReadOnlyList<string> Badges(GistSummary gist)
    {
        ArgumentNullException.ThrowIfNull(gist);

        return new List<string>
        {
            Visibility(gist.Public),
            FileCount(gist.FileCount),
        };
    }

    /// <summary>
    /// The metadata block of the gist screen: whether it is public, who owns it, when it was created and when
    /// it last changed, how many comments it holds, and its address. One line per fact.
    /// </summary>
    public static IReadOnlyList<string> MetadataLines(GistDetail gist)
    {
        ArgumentNullException.ThrowIfNull(gist);

        return new List<string>
        {
            Strings.Format(Ar.Common.Label.Line, Ar.Gist.View.Visibility, Visibility(gist.Public)),
            Strings.Format(Ar.Common.Label.Line, Ar.Gist.View.Owner, Bidi.Isolate(gist.OwnerLogin)),
            Strings.Format(Ar.Common.Label.Line, Ar.Gist.View.Created, Bidi.Isolate(DateText.Format(gist.CreatedAt))),
            Strings.Format(Ar.Common.Label.Line, Ar.Gist.View.Updated, Bidi.Isolate(DateText.Format(gist.UpdatedAt))),
            Strings.Format(Ar.Common.Label.Line, Ar.Gist.View.Comments, CommentCount(gist.CommentCount)),
            Strings.Format(Ar.Gist.View.Address, Bidi.Isolate(gist.HtmlUrl)),
        };
    }

    /// <summary>The count of comments on a gist, including the "no comments" case.</summary>
    public static string CommentCount(int count) => count <= 0
        ? Ar.Gist.View.NoComments
        : Strings.Format(Ar.Gist.View.Comment.Count, NumberText.Format(count));

    /// <summary>The accessible name of one file row: its name, its size and its language when GitHub reports one.</summary>
    public static string DescribeFile(int oneBasedIndex, GistFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return string.IsNullOrWhiteSpace(file.Language)
            ? Strings.Format(
                Ar.Gist.View.File.A11y,
                Bidi.Isolate(NumberText.Format(oneBasedIndex)),
                Bidi.Isolate(file.Name),
                Bidi.Isolate(SizeText.Format(file.Size)))
            : Strings.Format(
                Ar.Gist.View.File.A11yLanguage,
                Bidi.Isolate(NumberText.Format(oneBasedIndex)),
                Bidi.Isolate(file.Name),
                Bidi.Isolate(SizeText.Format(file.Size)),
                Bidi.Isolate(file.Language!));
    }

    /// <summary>
    /// The text a file row shows under its name: the sentence for a file whose text GitHub truncated, and
    /// nothing when the text is complete, because the text itself is what the reader opens.
    /// </summary>
    public static string FileNote(GistFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return file.Truncated ? Ar.Gist.View.File.Truncated : string.Empty;
    }

    /// <summary>The element id a screen restores focus to for this gist.</summary>
    public static string FocusId(string gistId) => "gist:" + gistId;

    /// <summary>The element id a screen restores focus to for one file.</summary>
    public static string FileFocusId(int zeroBasedIndex) => "gistFile:" + NumberText.Format(zeroBasedIndex);

    /// <summary>The sentence spoken after a gist was created, with its id.</summary>
    public static string Created(string gistId) =>
        Strings.Format(Ar.Gist.Write.Created, Bidi.Isolate(gistId));

    /// <summary>The sentence spoken after a gist was changed, with its id.</summary>
    public static string Updated(string gistId) =>
        Strings.Format(Ar.Gist.Write.Updated, Bidi.Isolate(gistId));

    /// <summary>What a failed creation says: first that nothing was created, then the classified reason.</summary>
    public static string CreateFailed(GitHubError error) => Failure(Ar.Gist.Write.ErrorCreate, error);

    /// <summary>What a failed edit says: the change was not saved, and why.</summary>
    public static string UpdateFailed(GitHubError error) => Failure(Ar.Gist.Write.ErrorUpdate, error);

    /// <summary>
    /// The question the confirmation step reads out before a gist is created: whether it is public, and the
    /// name of the file it starts with, so the reader hears exactly what will be published.
    /// </summary>
    public static string ConfirmCreate(GistDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return Strings.Format(
            Ar.Gist.Write.ConfirmCreateBody,
            Visibility(draft.Public),
            Bidi.Isolate(draft.FileName.Trim()));
    }

    /// <summary>
    /// The question the confirmation step reads out before an edit is saved: the gist, and what will change,
    /// one item per line, so a reader who only meant to change a description never saves a file by accident.
    /// </summary>
    public static string ConfirmUpdate(string gistId, bool descriptionChanges, string? fileName)
    {
        var changes = new List<string>();

        if (descriptionChanges)
        {
            changes.Add(Ar.Gist.Write.ChangeDescription);
        }

        if (fileName is { Length: > 0 })
        {
            changes.Add(Strings.Format(Ar.Gist.Write.ChangeFile, Bidi.Isolate(fileName)));
        }

        return Strings.Format(
            Ar.Gist.Write.ConfirmUpdateBody,
            Bidi.Isolate(gistId),
            Bidi.Isolate(Join(changes)));
    }

    /// <summary>
    /// One failure sentence for a write. A failure GitHub answered says what did not happen. A failure that
    /// never produced an answer cannot say that: the request may have reached GitHub, so the sentence says
    /// the outcome is unconfirmed and points at the gist to check before trying again.
    /// </summary>
    private static string Failure(string notDoneTemplate, GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var template = Unconfirmed(error) ? Ar.Gist.Write.Unconfirmed : notDoneTemplate;

        return Strings.Format(template, ErrorText.Body(error));
    }

    /// <summary>
    /// True for the failures where GitHub never said what happened: a transport failure, or a reply the app
    /// could not read. Every other kind is an answer, and an answer that did not apply the write.
    /// </summary>
    private static bool Unconfirmed(GitHubError error) =>
        error.Kind is GitHubErrorKind.Network or GitHubErrorKind.Unknown or GitHubErrorKind.Canceled;

    /// <summary>Joins values with the Arabic comma the catalog defines, never a Latin one.</summary>
    public static string Join(IReadOnlyList<string> values) =>
        string.Join(Ar.Common.List.Separator + " ", values);
}
