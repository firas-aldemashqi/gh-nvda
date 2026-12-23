namespace GhNvda.Services.Releases;

/// <summary>
/// Turns what GitHub calls a file into a path this machine accepts, and never lets two downloads
/// overwrite each other. Asset names come from a repository, so they are user data: they are kept as
/// they are wherever the file system allows it, and only the characters Windows refuses are replaced.
/// The rules here are pure string work, which is what makes them testable without touching a disk.
/// </summary>
public static class DownloadPaths
{
    /// <summary>The characters Windows refuses in a file or folder name, plus the ones that separate paths.</summary>
    private static readonly char[] Forbidden =
    {
        '\\', '/', ':', '*', '?', '"', '<', '>', '|', '\0', '\r', '\n', '\t',
    };

    /// <summary>The longest name written, extension included. Well under the Windows limit, so a path
    /// made of several long parts still fits.</summary>
    private const int MaxNameLength = 120;

    /// <summary>What a name becomes when nothing usable is left of it.</summary>
    private const string Fallback = "asset";

    /// <summary>
    /// The folder one repository's downloads go to: <c>owner-repository</c> under the download root.
    /// Both parts are user data and both are sanitised, because a repository name can carry a character
    /// a file system will not.
    /// </summary>
    public static string FolderName(string owner, string repository) =>
        Safe(owner) + "-" + Safe(repository);

    /// <summary>One file name, with every character Windows refuses replaced and the length bounded.</summary>
    public static string Safe(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Fallback;
        }

        var builder = new System.Text.StringBuilder(name.Length);

        foreach (var character in name.Trim())
        {
            builder.Append(Array.IndexOf(Forbidden, character) >= 0 ? '-' : character);
        }

        var cleaned = builder.ToString().Trim(' ', '.');

        // A name that is only dots would be a parent or current directory reference, and a name that is
        // only separators would be empty after the trim above.
        if (cleaned.Length == 0 || cleaned.All(character => character == '.'))
        {
            return Fallback;
        }

        return cleaned.Length <= MaxNameLength ? cleaned : Shorten(cleaned);
    }

    /// <summary>
    /// A path in <paramref name="folder"/> that is free: the name itself, or the name with a number
    /// before its extension when that file is already there. A second download never replaces the first.
    /// </summary>
    public static string UniqueFile(string folder, string fileName)
    {
        var name = Safe(fileName);
        var candidate = Path.Combine(folder, name);

        if (!File.Exists(candidate))
        {
            return candidate;
        }

        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);

        for (var number = 2; number < 1000; number++)
        {
            candidate = Path.Combine(folder, stem + "-" + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + extension);

            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(folder, stem + "-" + Guid.NewGuid().ToString("n") + extension);
    }

    /// <summary>
    /// Cuts a long name down while keeping its extension, so a reader can still see what kind of file
    /// arrived.
    /// </summary>
    private static string Shorten(string name)
    {
        var extension = Path.GetExtension(name);

        if (extension.Length >= MaxNameLength)
        {
            return name[..MaxNameLength];
        }

        var stem = Path.GetFileNameWithoutExtension(name);
        var room = MaxNameLength - extension.Length;

        return stem.Length <= room ? name : stem[..room] + extension;
    }
}
