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

    /// <summary>
    /// The name the installer keeps inside the install folder. It is fixed, not the release file's name:
    /// the uninstall entry has to point at a file that is really there, and a version in the file name
    /// would break that entry at the next release.
    /// </summary>
    public const string SetupFileName = "GhNvda-Setup.exe";

    /// <summary>
    /// The AppUserModelID an unpackaged app needs before Windows will show its toast notifications.
    /// The installer registers it and puts it on the Start menu shortcut; the app only raises the toast.
    /// </summary>
    public const string AppUserModelId = "GhNvda.GitHub.Client";

    /// <summary>The product version, taken from the build rather than written here.</summary>
    public static string ProductVersion
    {
        get
        {
            var version = typeof(InstallerPaths).Assembly.GetName().Version;

            return version is null ? "0.0.0" : version.ToString(3);
        }
    }

    /// <summary>Catalog key for a package with no payload next to it.</summary>
    public const string PayloadMissingKey = "Install.PayloadMissing";

    /// <summary>
    /// The install folder for one scope: Program Files for everyone, and a folder inside the user's own
    /// AppData for one account, which is what makes a per-user install need no administrator rights.
    /// </summary>
    public static string InstallDirectoryFor(InstallScope scope) => scope == InstallScope.AllUsers
        ? DefaultInstallDirectory
        : PerUserInstallDirectory;

    /// <summary>The per-user install folder: %LOCALAPPDATA%\GhNvda.</summary>
    public static string PerUserInstallDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            if (string.IsNullOrWhiteSpace(root))
            {
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local");
            }

            return Path.Combine(root, ProductName);
        }
    }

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

    /// <summary>The installer inside an install folder: what the uninstall entry runs.</summary>
    public static string SetupPath(string installDirectory) =>
        Path.Combine(installDirectory, SetupFileName);

    /// <summary>The registry key that registers the AppUserModelID for this user.</summary>
    public static string AppUserModelIdKeyPath =>
        @"Software\Classes\AppUserModelId\" + AppUserModelId;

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
