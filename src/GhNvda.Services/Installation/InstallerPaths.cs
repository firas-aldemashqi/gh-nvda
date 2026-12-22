namespace GhNvda.Services.Installation;

/// <summary>
/// The fixed facts of an installation: where it goes, what it is called, and which rules the path keeps.
/// Latin only, because this machine also has Arabic folders: an install path containing Arabic is
/// refused rather than half-working.
/// Pure logic with no Windows call in it, so the tests run anywhere.
/// </summary>
public static class InstallerPaths
{
    /// <summary>The product name used for folders, shortcuts and the uninstall key. Latin, always.</summary>
    public const string ProductName = "GhNvda";

    /// <summary>The default install folder under Program Files.</summary>
    public const string DefaultInstallDirectory = @"C:\Program Files\GhNvda";

    /// <summary>The executable the shortcut points at.</summary>
    public const string ExecutableName = "GhNvda.App.exe";

    /// <summary>Catalog key for a package with no payload next to it.</summary>
    public const string PayloadMissingKey = "Install.PayloadMissing";

    /// <summary>The uninstall key, under HKLM, that makes the app appear in Windows settings.</summary>
    public const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GhNvda";

    /// <summary>True when every character of the path is ASCII, which is the rule this project keeps.</summary>
    public static bool IsLatinPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        foreach (var character in path)
        {
            if (character > 0x7F)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when the path is rooted, which a target folder must be.</summary>
    public static bool IsAbsolute(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'))
        {
            return true;
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        return Path.IsPathRooted(path);
    }

    /// <summary>The shortcut file in the all-users Start menu.</summary>
    public static string StartMenuShortcutPath(string commonProgramsFolder) =>
        Path.Combine(commonProgramsFolder, ProductName + ".lnk");

    /// <summary>The shortcut file on the all-users desktop.</summary>
    public static string DesktopShortcutPath(string publicDesktopFolder) =>
        Path.Combine(publicDesktopFolder, ProductName + ".lnk");

    /// <summary>The app executable inside an install folder.</summary>
    public static string ExecutablePath(string installDirectory) =>
        Path.Combine(installDirectory, ExecutableName);

    /// <summary>
    /// Checks a candidate folder and reports the reason key when it is refused. Never throws.
    /// </summary>
    public static bool IsAcceptableInstallDirectory(string path, out string? problemKey)
    {
        problemKey = null;

        if (!IsAbsolute(path) || !IsLatinPath(path))
        {
            problemKey = "Install.PathNotLatin";
            return false;
        }

        return true;
    }
}
