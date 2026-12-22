using System.IO;
using System.IO.Compression;

namespace GhNvda.Services.Installation;

/// <summary>
/// The payload the installer carries, inside the installer itself: one file to download, no folder to
/// unpack, nothing to keep next to the exe.
///
/// The extraction is deliberately narrow. It writes only into a directory it just created under the
/// user's own temporary folder (which Windows already restricts to that user), it refuses any entry whose
/// path tries to leave that directory, and it removes the directory when the install ends, including when
/// the install fails. Nothing is extracted next to the installer, into Program Files, or anywhere another
/// account could plant a file.
/// </summary>
public static class PayloadExtractor
{
    /// <summary>The name of the embedded payload, as the release build adds it to the assembly.</summary>
    public const string ResourceName = "GhNvda.Installer.payload.zip";

    /// <summary>The prefix of the temporary folder, so a leftover is recognisable as ours.</summary>
    public const string TemporaryPrefix = "GhNvda-Setup-";

    /// <summary>Catalog key for an installer that carries no payload.</summary>
    public const string MissingPayloadKey = "Install.PayloadMissing";

    /// <summary>
    /// A fresh folder under the user's temporary directory, named so a leftover can be found and deleted.
    /// The caller owns it and must delete it.
    /// </summary>
    public static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), TemporaryPrefix + Guid.NewGuid().ToString("N"));

        if (Directory.Exists(path))
        {
            // A collision on a fresh GUID is not something to guess about: take the next one.
            path = Path.Combine(Path.GetTempPath(), TemporaryPrefix + Guid.NewGuid().ToString("N"));
        }

        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    /// Extracts a zip payload into an empty directory the caller created. Entry paths that are rooted or
    /// that climb out with ".." are refused rather than written: a payload is ours, but a reader that
    /// trusts a path is how an archive turns into a write anywhere.
    /// </summary>
    public static IReadOnlyList<string> Extract(Stream payload, string destination)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);

        if (!Directory.Exists(destination))
        {
            throw new DirectoryNotFoundException(destination);
        }

        var written = new List<string>();
        using var archive = new ZipArchive(payload, ZipArchiveMode.Read, leaveOpen: true);

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                // A directory entry; the files below create what they need.
                continue;
            }

            var relative = entry.FullName.Replace('\\', '/');

            // Refused on any platform: a leading separator, a drive letter, or a segment that climbs out.
            // Path.IsPathRooted alone is not enough, because "C:/x" is not rooted on Unix.
            var rooted = Path.IsPathRooted(relative)
                || relative.StartsWith('/')
                || relative.StartsWith('\\')
                || (relative.Length >= 2 && char.IsLetter(relative[0]) && relative[1] == ':');

            if (rooted || relative.Split('/').Any(segment => segment == ".."))
            {
                throw new InvalidDataException("the payload contains an unsafe path: " + entry.FullName);
            }

            var target = Path.GetFullPath(Path.Combine(destination, relative));
            var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("the payload writes outside its folder: " + entry.FullName);
            }

            var folder = Path.GetDirectoryName(target);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            using (var source = entry.Open())
            using (var file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(file);
            }

            written.Add(target);
        }

        return written;
    }

    /// <summary>
    /// Removes the temporary folder and everything in it. Best effort by design: a file still held open
    /// must not turn a finished install into a failure, and the next run sweeps the rest.
    /// </summary>
    public static void DeleteTemporaryDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return;
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(150);
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Deletes every leftover from an earlier run that was killed before it could clean up. Only folders
    /// this installer names are touched, and only when they are ours.
    /// </summary>
    public static int SweepLeftovers(string temporaryRoot)
    {
        if (string.IsNullOrWhiteSpace(temporaryRoot) || !Directory.Exists(temporaryRoot))
        {
            return 0;
        }

        var removed = 0;

        foreach (var directory in Directory.EnumerateDirectories(temporaryRoot, TemporaryPrefix + "*"))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
                removed++;
            }
            catch (IOException)
            {
                // Still in use by something; leave it.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return removed;
    }
}
