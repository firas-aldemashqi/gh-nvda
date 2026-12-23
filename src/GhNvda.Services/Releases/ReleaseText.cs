using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Releases;

/// <summary>
/// Every Arabic sentence a release screen shows, built in one place so it can be tested without a window
/// and so the list, the detail screen and the announcements never word the same fact differently.
///
/// Two rules shape every line here. A row is two lines: a title line that names the thing, and a
/// metadata line that says when it happened and what state it is in, in words rather than in a flag. And
/// a Latin value inside an Arabic sentence is isolated with <see cref="Bidi.Isolate"/>, so a tag such as
/// <c>v1.2.0</c> keeps its own order and the Arabic around it cannot move it.
/// </summary>
public static class ReleaseText
{
    /// <summary>The title line of one release row: its name and the tag it was cut from.</summary>
    public static string TitleLine(ReleaseInfo release)
    {
        ArgumentNullException.ThrowIfNull(release);

        return string.IsNullOrWhiteSpace(release.Name)
            ? Strings.Format(Ar.Release.List.Item.TitleNoName, Bidi.Isolate(release.TagName))
            : Strings.Format(
                Ar.Release.List.Item.Title,
                Bidi.Isolate(release.Name!),
                Bidi.Isolate(release.TagName));
    }

    /// <summary>The metadata line of one release row: when it was published, its file count and its state.</summary>
    public static string MetadataLine(ReleaseInfo release)
    {
        ArgumentNullException.ThrowIfNull(release);

        var parts = new List<string> { PublishedPart(release), AssetCount(release.AssetTotalCount) };
        parts.AddRange(StateWords(release));

        return Join(parts);
    }

    /// <summary>One release row as a reader hears it: the title line, then the metadata line.</summary>
    public static string DescribeRow(ReleaseInfo release) =>
        TitleLine(release) + Environment.NewLine + MetadataLine(release);

    /// <summary>
    /// The state of a release in words. GitHub reports three flags that overlap, so a release can be a
    /// draft and a pre-release at once, and the row says every word that is true of it. A release with no
    /// flag set is a published release, which is said rather than left as silence.
    /// </summary>
    public static IReadOnlyList<string> StateWords(ReleaseInfo release)
    {
        ArgumentNullException.ThrowIfNull(release);

        var words = new List<string>();

        if (release.IsDraft)
        {
            words.Add(Ar.Release.List.Draft);
        }

        if (release.IsPrerelease)
        {
            words.Add(Ar.Release.List.PreRelease);
        }

        if (release.IsLatest)
        {
            words.Add(Ar.Release.List.Latest);
        }

        if (words.Count == 0)
        {
            words.Add(Ar.Release.List.State.Published);
        }

        return words;
    }

    /// <summary>How many files a release carries, as a count that reads correctly for every number.</summary>
    public static string AssetCount(int count) =>
        Strings.Format(Ar.Release.List.Asset.Count, NumberText.Format(count));

    /// <summary>How often one file has been downloaded.</summary>
    public static string DownloadCount(int count) =>
        Strings.Format(Ar.Release.List.DownloadCount, NumberText.Format(count));

    /// <summary>
    /// One file row: the action and the file with its size on the title line, and how often it has been
    /// downloaded on the metadata line.
    /// </summary>
    public static string DescribeAsset(ReleaseAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        var title = Strings.Format(
            Ar.Release.List.Asset.A11y,
            Bidi.Isolate(asset.Name),
            Bidi.Isolate(SizeText.Format(asset.SizeInBytes)));

        return title + Environment.NewLine + DownloadCount(asset.DownloadCount);
    }

    /// <summary>The line that names the repository a release list belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Release.List.Repository, Bidi.Isolate(fullName));

    /// <summary>One tag row: the tag with the date of the commit it points at.</summary>
    public static string DescribeTagRow(TagInfo tag)
    {
        ArgumentNullException.ThrowIfNull(tag);

        return TagTitleLine(tag) + Environment.NewLine + TagMetadataLine();
    }

    /// <summary>The title line of a tag row: the tag, then the date of its commit.</summary>
    public static string TagTitleLine(TagInfo tag)
    {
        ArgumentNullException.ThrowIfNull(tag);

        var date = tag.CommittedAt is { } committed
            ? Bidi.Isolate(DateText.FormatDate(committed))
            : Ar.Release.List.TagUnknownDate;

        return Strings.Format(Ar.Release.List.TagLine, Bidi.Isolate(tag.Name), date);
    }

    /// <summary>The metadata line of a tag row: a tag on its own is not a published release.</summary>
    public static string TagMetadataLine() => Ar.Release.List.TagNoRelease;

    /// <summary>
    /// The metadata block of the detail screen: one line per fact, so a reader can step through them
    /// instead of hearing one long sentence.
    /// </summary>
    public static IReadOnlyList<string> DetailLines(ReleaseInfo release)
    {
        ArgumentNullException.ThrowIfNull(release);

        var lines = new List<string>
        {
            Strings.Format(Ar.Common.Label.Line, Ar.Release.Detail.State.Label, Join(StateWords(release))),
            Strings.Format(Ar.Release.List.Tag, Bidi.Isolate(release.TagName)),
            PublishedPart(release),
            Strings.Format(Ar.Release.Detail.Author, Bidi.Isolate(release.AuthorLogin)),
            Strings.Format(Ar.Common.Label.Line, Ar.Release.List.Assets, NumberText.Format(release.AssetTotalCount)),
        };

        return lines;
    }

    /// <summary>The element id a screen restores focus to for one release.</summary>
    public static string FocusId(string tagName) => "release:" + tagName;

    /// <summary>The element id a screen restores focus to for one tag.</summary>
    public static string TagFocusId(string tagName) => "tag:" + tagName;

    /// <summary>The element id a screen restores focus to for one file, by its place in the list.</summary>
    public static string AssetFocusId(int zeroBasedIndex) => "asset:" + NumberText.Format(zeroBasedIndex);

    /// <summary>The sentence that says where a finished download went.</summary>
    public static string SavedLine(string filePath) => Strings.Format(Ar.Progress.Download.Saved, filePath);

    /// <summary>The sentence that names the file a download is bringing.</summary>
    public static string DownloadStarted(string assetName) =>
        Strings.Format(Ar.Progress.Download.Started, Bidi.Isolate(assetName));

    /// <summary>The line that carries how far a download has come, in bytes and in per cent.</summary>
    public static string DownloadProgress(long bytes, long total, int percent) =>
        Strings.Format(
            Ar.Progress.Download.Status,
            Bidi.Isolate(SizeText.Format(bytes)),
            Bidi.Isolate(SizeText.Format(total)),
            NumberText.Format(percent));

    /// <summary>The line a finished download leaves on the screen: what arrived and where it went.</summary>
    public static string DownloadFinished(string assetName, string filePath) =>
        Strings.Format(Ar.Progress.Download.Completed, Bidi.Isolate(assetName)) + Environment.NewLine + SavedLine(filePath);

    /// <summary>The line a failed download leaves on the screen: what failed.</summary>
    public static string DownloadFailed(string assetName) =>
        Strings.Format(Ar.A11y.Announce.DownloadFailed, Bidi.Isolate(assetName));

    /// <summary>The line a cancelled download leaves on the screen.</summary>
    public static string DownloadCancelled() => Ar.Progress.Download.Cancelled;

    /// <summary>Joins values with the Arabic comma the catalog defines, never a Latin one.</summary>
    public static string Join(IReadOnlyList<string> values) =>
        string.Join(Ar.Common.List.Separator + " ", values);

    private static string PublishedPart(ReleaseInfo release) =>
        release.PublishedAt is { } published
            ? Strings.Format(Ar.Release.List.PublishedAt, Bidi.Isolate(DateText.FormatDate(published)))
            : Ar.Release.List.NotPublished;
}
