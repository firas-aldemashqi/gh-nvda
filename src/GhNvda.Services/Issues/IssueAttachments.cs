using System.IO;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Issues;

/// <summary>What kind of file an attachment is, because GitHub allows a different size for each kind.</summary>
public enum IssueAttachmentKind
{
    /// <summary>An image: png, gif, jpg, jpeg or svg.</summary>
    Image,

    /// <summary>A video: mp4, mov or webm.</summary>
    Video,

    /// <summary>Anything else GitHub accepts in a comment.</summary>
    Other,
}

/// <summary>Why a file was not taken as an attachment.</summary>
public enum IssueAttachmentProblem
{
    /// <summary>Nothing went wrong.</summary>
    None,

    /// <summary>No path was given.</summary>
    NoPath,

    /// <summary>There is no file at that path on this machine.</summary>
    NotFound,

    /// <summary>The file is larger than the limit GitHub documents for its kind.</summary>
    TooLarge,
}

/// <summary>
/// One file the reader wants to reference from an issue, with the address GitHub gave it after it was
/// uploaded there.
///
/// What this can and cannot do is the honest part: GitHub's REST API has no endpoint that uploads a file
/// to an issue or a comment. Its own page says a file is attached by dropping it into the box in the
/// browser, and the two requests that would make it possible are still open on GitHub's tracker. So the
/// app checks the file the reader picked, says what GitHub allows, and builds the Markdown link from the
/// address the reader brings back. It never uploads anything and never pretends it did.
/// https://docs.github.com/en/get-started/writing-on-github/working-with-advanced-formatting/attaching-files
/// </summary>
public sealed record IssueAttachment(string FileName, long SizeBytes, string? Url)
{
    /// <summary>True when GitHub's address for the file is known, which is what makes a link possible.</summary>
    public bool HasUrl => !string.IsNullOrWhiteSpace(Url);

    /// <summary>What kind of file this is, from its extension.</summary>
    public IssueAttachmentKind Kind => IssueAttachments.KindOf(FileName);

    /// <summary>
    /// The Markdown this attachment contributes: a link when its address is known, and its own name when
    /// it is not, so a reader sees in the posted text which files still need uploading.
    /// </summary>
    public string Markdown() => HasUrl
        ? "[" + FileName + "](" + Url!.Trim() + ")"
        : FileName;
}

/// <summary>
/// The attachment step of the issue form: what GitHub accepts, what a chosen file costs, and the Markdown
/// a list of attachments adds to a description.
/// </summary>
public static class IssueAttachments
{
    /// <summary>The documented ceiling for an image or a gif: 10 MB.</summary>
    public const long ImageLimitBytes = 10L * 1024 * 1024;

    /// <summary>The documented ceiling for a video on a paid plan: 100 MB. A free plan allows 10 MB, and the app keeps the wider one.</summary>
    public const long VideoLimitBytes = 100L * 1024 * 1024;

    /// <summary>The documented ceiling for every other file: 25 MB.</summary>
    public const long OtherLimitBytes = 25L * 1024 * 1024;

    /// <summary>The kind of a file, from its extension. An unknown extension is treated as "other file".</summary>
    public static IssueAttachmentKind KindOf(string? fileName)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();

        return extension switch
        {
            ".png" or ".gif" or ".jpg" or ".jpeg" or ".svg" => IssueAttachmentKind.Image,
            ".mp4" or ".mov" or ".webm" => IssueAttachmentKind.Video,
            _ => IssueAttachmentKind.Other,
        };
    }

    /// <summary>The size limit GitHub documents for one kind of file.</summary>
    public static long LimitFor(IssueAttachmentKind kind) => kind switch
    {
        IssueAttachmentKind.Image => ImageLimitBytes,
        IssueAttachmentKind.Video => VideoLimitBytes,
        _ => OtherLimitBytes,
    };

    /// <summary>
    /// Takes one file the reader named. The file itself is only read for its name and its size: nothing is
    /// copied, nothing is uploaded, and a path that does not exist is reported instead of being added.
    /// </summary>
    public static bool TryAdd(string? path, string? url, out IssueAttachment? attachment, out IssueAttachmentProblem problem)
    {
        attachment = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            problem = IssueAttachmentProblem.NoPath;
            return false;
        }

        FileInfo file;

        try
        {
            file = new FileInfo(path!.Trim());
        }
        catch (ArgumentException)
        {
            problem = IssueAttachmentProblem.NotFound;
            return false;
        }
        catch (NotSupportedException)
        {
            problem = IssueAttachmentProblem.NotFound;
            return false;
        }
        catch (PathTooLongException)
        {
            problem = IssueAttachmentProblem.NotFound;
            return false;
        }

        if (!file.Exists)
        {
            problem = IssueAttachmentProblem.NotFound;
            return false;
        }

        var kind = KindOf(file.Name);

        if (file.Length > LimitFor(kind))
        {
            problem = IssueAttachmentProblem.TooLarge;
            return false;
        }

        attachment = new IssueAttachment(file.Name, file.Length, string.IsNullOrWhiteSpace(url) ? null : url!.Trim());
        problem = IssueAttachmentProblem.None;
        return true;
    }

    /// <summary>
    /// The description with the attachment list appended, which is what the form sends. A description with
    /// no attachments is returned untouched, so a reader who attached nothing posts exactly what was typed.
    /// </summary>
    public static string AppendToBody(string? body, IReadOnlyList<IssueAttachment> attachments)
    {
        if (attachments.Count == 0)
        {
            return body ?? string.Empty;
        }

        var lines = new List<string>
        {
            string.IsNullOrWhiteSpace(body) ? string.Empty : body!.TrimEnd(),
            string.Empty,
            "## " + Ar.Issue.Attach.SectionHeading,
            string.Empty,
        };

        foreach (var attachment in attachments)
        {
            lines.Add("- " + attachment.Markdown());

            if (!attachment.HasUrl)
            {
                lines.Add("  - " + Strings.Format(Ar.Issue.Attach.NotUploaded, attachment.FileName));
            }
        }

        return string.Join("\n", lines).Trim() + "\n";
    }

    /// <summary>The Arabic sentence for the size limit of one kind of file.</summary>
    public static string LimitSentence(IssueAttachmentKind kind) => kind switch
    {
        IssueAttachmentKind.Image => Ar.Issue.Attach.Limit.Image,
        IssueAttachmentKind.Video => Ar.Issue.Attach.Limit.Video,
        _ => Ar.Issue.Attach.Limit.Other,
    };
}
