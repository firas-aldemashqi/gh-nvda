using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Releases;

/// <summary>
/// Every Arabic sentence the release-writing screens show, built in one place so it can be tested without
/// a window and so the form, the confirmation and the announcement never word the same fact differently.
///
/// Two rules shape every line here, the same two the reading screens follow: a Latin value inside an
/// Arabic sentence is isolated with <see cref="Bidi.Isolate"/> so it keeps its own order, and a sentence
/// says what happened rather than naming a flag. A draft is said as a draft, because "draft: true" is a
/// word from GitHub's data model and not a word a person reads.
/// </summary>
public static class ReleaseWriteText
{
    /// <summary>The longest tag this form accepts, which is GitHub's own limit for a ref name.</summary>
    public const int MaxTagLength = 255;

    /// <summary>
    /// True when the tag can be sent. GitHub refuses a ref with a space or with one of the characters git
    /// reserves, and a refusal after a confirmation dialog is a worse experience than a sentence before
    /// one. Only the two rules the form can state plainly are checked here; the rest is GitHub's answer.
    /// </summary>
    public static bool IsUsableTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var trimmed = tag.Trim();

        if (trimmed.Length > MaxTagLength)
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (char.IsWhiteSpace(character) || character is '~' or '^' or ':' or '?' or '*' or '[' or '\\')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The question asked before a release is created: what will exist, in which repository, and what the
    /// two flags mean for it. One line per fact, so a reader can step through them.
    /// </summary>
    public static string ConfirmCreate(NewReleaseDraft draft, string fullName)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var lines = new List<string>
        {
            Strings.Format(
                Ar.Release.Write.CreateBody,
                Bidi.Isolate(fullName),
                Bidi.Isolate(draft.TagName.Trim())),
        };

        if (draft.IsDraft)
        {
            lines.Add(Ar.Release.Write.CreateDraftNote);
        }

        if (draft.IsPrerelease)
        {
            lines.Add(Ar.Release.Write.CreatePreNote);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// What a reader hears after a release is created. A draft is said to be a draft, because a person who
    /// believes they published and did not is the one mistake this sentence exists to prevent.
    /// </summary>
    public static string Created(ReleaseInfo release, string fullName)
    {
        ArgumentNullException.ThrowIfNull(release);

        return release.IsDraft
            ? Strings.Format(Ar.Release.Write.CreatedDraft, Bidi.Isolate(release.DisplayName))
            : Strings.Format(
                Ar.Release.Write.Created,
                Bidi.Isolate(release.DisplayName),
                Bidi.Isolate(fullName));
    }

    /// <summary>
    /// The question asked before an edit is saved: what will be written, on which release, and what the
    /// two flags now mean for it. Publishing a draft is said out loud, because that is the edit people
    /// make by accident when they uncheck the box to see what it does.
    /// </summary>
    public static string ConfirmUpdate(ReleaseChanges changes, string displayName, string fullName, bool wasDraft)
    {
        ArgumentNullException.ThrowIfNull(changes);

        var lines = new List<string>
        {
            Strings.Format(
                Ar.Release.Write.EditBody,
                Bidi.Isolate(displayName),
                Bidi.Isolate(fullName)),
        };

        if (changes.IsDraft)
        {
            lines.Add(Ar.Release.Write.CreateDraftNote);
        }
        else if (wasDraft)
        {
            lines.Add(Ar.Release.Write.PublishNote);
        }

        if (changes.IsPrerelease)
        {
            lines.Add(Ar.Release.Write.CreatePreNote);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The question asked before a release is deleted, including the part people forget: the tag stays.</summary>
    public static string ConfirmDelete(ReleaseInfo release, string fullName)
    {
        ArgumentNullException.ThrowIfNull(release);

        return Strings.Format(
            Ar.Release.Write.DeleteBody,
            Bidi.Isolate(release.DisplayName),
            Bidi.Isolate(fullName));
    }

    /// <summary>What a reader hears after a release is deleted: the release went, and the tag did not.</summary>
    public static string Deleted(string displayName, string tagName) =>
        Strings.Format(
            Ar.Release.Write.Deleted,
            Bidi.Isolate(displayName),
            Bidi.Isolate(tagName));

    /// <summary>What a reader hears after a release is edited.</summary>
    public static string Updated(string displayName) =>
        Strings.Format(Ar.Release.Write.Updated, Bidi.Isolate(displayName));

    /// <summary>The question asked before a file is uploaded: which file, how big, and to which release.</summary>
    public static string ConfirmUpload(string fileName, long sizeInBytes, string releaseName) =>
        Strings.Format(
            Ar.Release.Write.UploadBody,
            Bidi.Isolate(fileName),
            Bidi.Isolate(SizeText.Format(sizeInBytes)),
            Bidi.Isolate(releaseName));

    /// <summary>The sentence that names the file an upload is sending.</summary>
    public static string UploadStarted(string fileName) =>
        Strings.Format(Ar.Release.Write.UploadStarted, Bidi.Isolate(fileName));

    /// <summary>The sentence that ends a finished upload.</summary>
    public static string UploadFinished(string fileName) =>
        Strings.Format(Ar.Release.Write.UploadFinished, Bidi.Isolate(fileName));

    /// <summary>The line a failed upload leaves on the screen: what failed.</summary>
    public static string UploadFailed(string fileName) =>
        Strings.Format(Ar.Release.Write.UploadFailed, Bidi.Isolate(fileName));

    /// <summary>
    /// The line that carries how far an upload has come, in bytes and in per cent. It is not a live
    /// region: the pane above it speaks at four milestones, and a sentence that changes with every chunk
    /// is a screen reader that cannot finish one.
    /// </summary>
    public static string UploadProgress(long sent, long total, int percent) =>
        Strings.Format(
            Ar.Progress.Download.Status,
            Bidi.Isolate(SizeText.Format(sent)),
            Bidi.Isolate(SizeText.Format(total)),
            NumberText.Format(percent));
}
