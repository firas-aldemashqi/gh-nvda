using System.IO;
using System.Security;
using GhNvda.Services.Installation;
using Microsoft.Win32;

namespace GhNvda.Installer;

/// <summary>
/// The work the window drives: copy the payload, make the shortcuts, write the uninstall entry, and undo
/// all of it. Every step reports progress and throws a message the window can show; nothing here decides
/// what the user reads.
///
/// What it deliberately does not touch: %LOCALAPPDATA%\GhNvda. Settings and the log belong to the user's
/// account and survive both an install and an uninstall.
/// </summary>
public sealed class InstallEngine
{
    private readonly string _payloadDirectory;

    /// <summary>Creates the engine over the payload that ships next to the installer.</summary>
    public InstallEngine(string payloadDirectory)
    {
        _payloadDirectory = payloadDirectory;
    }

    /// <summary>The folder the app is installed into, under Program Files.</summary>
    public static string InstallDirectory => InstallerPaths.DefaultInstallDirectory;

    /// <summary>True when the app is already in the install folder.</summary>
    public static bool IsInstalled() => File.Exists(InstallerPaths.ExecutablePath(InstallDirectory));

    /// <summary>Copies the payload, then the shortcuts, then the uninstall entry. Progress runs 0 to 100.</summary>
    public void Install(IProgress<int> progress)
    {
        if (!Directory.Exists(_payloadDirectory))
        {
            throw new InvalidOperationException("Payload missing: " + _payloadDirectory);
        }

        var target = InstallDirectory;

        if (!InstallerPaths.IsAcceptableInstallDirectory(target, out var problem))
        {
            throw new InvalidOperationException(problem ?? "Install.PathNotLatin");
        }

        Directory.CreateDirectory(target);

        var files = Directory.GetFiles(_payloadDirectory, "*", SearchOption.AllDirectories);
        var copied = 0;

        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(_payloadDirectory, file);
            var destination = Path.Combine(target, relative);
            var folder = Path.GetDirectoryName(destination);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.Copy(file, destination, overwrite: true);
            copied++;

            if (files.Length > 0)
            {
                progress.Report((int)(copied * 90.0 / files.Length));
            }
        }

        CreateShortcuts(InstallerPaths.ExecutablePath(target), target);
        progress.Report(95);
        WriteUninstallEntry(target, files.Length);
        progress.Report(100);
    }

    /// <summary>Removes the shortcuts, the uninstall entry and the install folder. Leaves AppData alone.</summary>
    public void Uninstall(IProgress<int> progress)
    {
        RemoveShortcuts();
        progress.Report(30);
        RemoveUninstallEntry();
        progress.Report(60);

        if (Directory.Exists(InstallDirectory))
        {
            Directory.Delete(InstallDirectory, recursive: true);
        }

        progress.Report(100);
    }

    private static void CreateShortcuts(string executable, string workingDirectory)
    {
        CreateShortcut(ShortcutPath(Environment.SpecialFolder.CommonPrograms), executable, workingDirectory);
        CreateShortcut(ShortcutPath(Environment.SpecialFolder.CommonDesktopDirectory), executable, workingDirectory);
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");

        if (shellType is null)
        {
            throw new InvalidOperationException("The Windows shell is not available.");
        }

        dynamic shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("The Windows shell could not be started.");
        dynamic link = shell.CreateShortcut(shortcutPath);
        link.TargetPath = targetPath;
        link.WorkingDirectory = workingDirectory;
        link.IconLocation = targetPath;
        link.Description = InstallerPaths.ProductName;
        link.Save();
    }

    private static string ShortcutPath(Environment.SpecialFolder folder) =>
        Path.Combine(Environment.GetFolderPath(folder), InstallerPaths.ProductName + ".lnk");

    private static void RemoveShortcuts()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.CommonDesktopDirectory })
        {
            try
            {
                var shortcut = ShortcutPath(folder);

                if (File.Exists(shortcut))
                {
                    File.Delete(shortcut);
                }
            }
            catch (IOException)
            {
                // A shortcut that cannot be removed is not worth failing an uninstall over.
            }
            catch (UnauthorizedAccessException)
            {
                // Same: the registry entry and the folder are the parts that matter.
            }
        }
    }

    private static void WriteUninstallEntry(string installDirectory, int fileCount)
    {
        using var key = Registry.LocalMachine.CreateSubKey(InstallerPaths.UninstallKeyPath)
            ?? throw new InvalidOperationException("The uninstall key could not be written.");

        var executable = InstallerPaths.ExecutablePath(installDirectory);
        var installer = Path.Combine(installDirectory, "GhNvda.Installer.exe");

        key.SetValue("DisplayName", InstallerPaths.ProductName);
        key.SetValue("DisplayVersion", "0.1.0");
        key.SetValue("Publisher", InstallerPaths.ProductName);
        key.SetValue("InstallLocation", installDirectory);
        key.SetValue("DisplayIcon", executable);
        key.SetValue("UninstallString", "\"" + installer + "\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", fileCount * 64, RegistryValueKind.DWord);
    }

    private static void RemoveUninstallEntry()
    {
        try
        {
            Registry.LocalMachine.DeleteSubKeyTree(InstallerPaths.UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch (SecurityException)
        {
            throw new InvalidOperationException("The uninstall entry could not be removed without elevation.");
        }
    }
}
