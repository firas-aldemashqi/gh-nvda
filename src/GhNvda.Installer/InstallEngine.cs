using System.IO;
using System.Security;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Installation;
using Microsoft.Win32;

namespace GhNvda.Installer;

/// <summary>
/// The work the window drives: decide how the app gets its .NET desktop runtime, copy the payload, make
/// the shortcuts, write the uninstall entry, and undo exactly that.
///
/// The runtime rule is the user's: a compatible runtime already on the machine is used and left untouched,
/// and the app runs on it from its own folder; anything else means the runtime the installer carries is
/// copied into the app's folder, so nothing machine-wide is created, registered or changed. What the
/// install added is written to a manifest, which is what an uninstall removes: a borrowed runtime never
/// appears in it, so uninstalling leaves it alone.
///
/// What it deliberately does not touch: %LOCALAPPDATA%\GhNvda. Settings and the log belong to the user's
/// account and survive both an install and an uninstall.
/// </summary>
public sealed class InstallEngine
{
    private const string AppFolder = "app";
    private const string RuntimeFolder = "runtime";
    /// <summary>The app's runtimeconfig, named after the executable it belongs to.</summary>
    private static readonly string RuntimeConfigName =
        Path.GetFileNameWithoutExtension(InstallerPaths.ExecutableName) + ".runtimeconfig.json";

    private readonly string _payloadDirectory;

    /// <summary>Creates the engine over the payload that ships next to the installer.</summary>
    public InstallEngine(string payloadDirectory)
    {
        _payloadDirectory = payloadDirectory;
    }

    /// <summary>The decision the last install made, for the window to show. Null before the first install.</summary>
    public InstallPlan? LastPlan { get; private set; }

    /// <summary>The folder the app's own files are laid down from.</summary>
    private string AppPayload => Directory.Exists(Path.Combine(_payloadDirectory, AppFolder))
        ? Path.Combine(_payloadDirectory, AppFolder)
        : _payloadDirectory;

    /// <summary>The folder the carried runtime is laid down from, when the package carries one.</summary>
    private string RuntimePayloadDirectory => Path.Combine(_payloadDirectory, RuntimeFolder);

    /// <summary>True when this package carries a runtime to fall back on.</summary>
    public bool CarriesRuntime => Directory.Exists(RuntimePayloadDirectory) && Directory.EnumerateFiles(RuntimePayloadDirectory, "*", SearchOption.AllDirectories).Any();

    /// <summary>What this machine offers, and what the install would do about it.</summary>
    public InstallPlan Plan() => InstallPlanner.For(DotnetDesktopRuntime.Detect(), CarriesRuntime);

    /// <summary>The folder the app is installed into, under Program Files.</summary>
    public static string InstallDirectory => InstallerPaths.DefaultInstallDirectory;

    /// <summary>True when the app is already in the install folder.</summary>
    public static bool IsInstalled() => File.Exists(InstallerPaths.ExecutablePath(InstallDirectory));

    /// <summary>
    /// Decides the runtime question, copies what the decision needs, then the shortcuts and the uninstall
    /// entry. <paramref name="planned"/> is called with the decision before anything is copied, so the
    /// window can say which case it found. Progress runs 0 to 100.
    /// </summary>
    public void Install(IProgress<int> progress, Action<InstallPlan>? planned = null)
    {
        if (!Directory.Exists(_payloadDirectory))
        {
            throw new InvalidOperationException(InstallerPaths.PayloadMissingKey);
        }

        var target = InstallDirectory;

        if (!InstallerPaths.IsAcceptableInstallDirectory(target, out var problem))
        {
            throw new InvalidOperationException(problem ?? "Install.PathNotLatin");
        }

        var plan = Plan();
        LastPlan = plan;
        planned?.Invoke(plan);

        if (plan.CopiesRuntime && !CarriesRuntime)
        {
            throw new InvalidOperationException(InstallPlanner.PayloadMissingKey);
        }

        Directory.CreateDirectory(target);

        var added = new List<string>();
        var sources = new List<(string Source, string Relative)>();

        foreach (var file in Directory.GetFiles(AppPayload, "*", SearchOption.AllDirectories))
        {
            sources.Add((file, Path.GetRelativePath(AppPayload, file)));
        }

        if (plan.CopiesRuntime)
        {
            foreach (var file in Directory.GetFiles(RuntimePayloadDirectory, "*", SearchOption.AllDirectories))
            {
                sources.Add((file, Path.GetRelativePath(RuntimePayloadDirectory, file)));
            }
        }

        var copied = 0;

        foreach (var (source, relative) in sources)
        {
            var destination = Path.Combine(target, relative);
            var folder = Path.GetDirectoryName(destination);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.Copy(source, destination, overwrite: true);
            added.Add(relative);
            copied++;

            if (sources.Count > 0)
            {
                progress.Report((int)(copied * 85.0 / sources.Count));
            }
        }

        if (plan.CopiesRuntime)
        {
            // The app runs on the runtime in its own folder, and the runtimeconfig has to name that exact
            // version: the host matches the name and version against the files that are there, so a guessed
            // version is an app that installs and then refuses to start. The version comes from the payload
            // that was just copied, never from a constant.
            var carried = RuntimePayload.ReadVersion(RuntimePayloadDirectory)
                ?? throw new InvalidOperationException(RuntimePayload.UnreadableVersionKey);

            var runtimeConfig = Path.Combine(target, RuntimeConfigName);
            var original = File.Exists(runtimeConfig) ? File.ReadAllText(runtimeConfig) : null;

            // The app's own runtimeconfig is rewritten, not replaced by a template: the target framework
            // and everything else the SDK wrote stay, and only the framework entry changes, at the exact
            // version of the runtime that was just copied.
            var rewritten = RuntimePayload.RewriteForRuntime(original ?? string.Empty, RuntimePayload.Format(carried), carry: true)
                ?? InstallPlanner.StandaloneRuntimeConfig(RuntimePayload.Format(carried));

            File.WriteAllText(runtimeConfig, rewritten);

            if (!added.Contains(RuntimeConfigName, StringComparer.OrdinalIgnoreCase))
            {
                added.Add(RuntimeConfigName);
            }
        }

        else
        {
            // Borrowing: the file names the runtime that was actually found on the machine, so the
            // runtimeconfig describes the runtime the app will use rather than an assumed one.
            var borrowed = RuntimePayload.Format(DotnetDesktopRuntime.Detect().Version);

            if (borrowed.Length > 0)
            {
                var runtimeConfig = Path.Combine(target, RuntimeConfigName);
                var original = File.Exists(runtimeConfig) ? File.ReadAllText(runtimeConfig) : null;

                var rewritten = RuntimePayload.RewriteForRuntime(original ?? string.Empty, borrowed, carry: false)
                    ?? InstallPlanner.BorrowedRuntimeConfig(borrowed);

                File.WriteAllText(runtimeConfig, rewritten);

                if (!added.Contains(RuntimeConfigName, StringComparer.OrdinalIgnoreCase))
                {
                    added.Add(RuntimeConfigName);
                }
            }
        }

        progress.Report(90);

        var manifest = new InstallManifest(plan.CopiesRuntime, added);
        File.WriteAllText(Path.Combine(target, InstallManifest.FileName), manifest.Serialize());

        CreateShortcuts(InstallerPaths.ExecutablePath(target), target);
        progress.Report(95);
        WriteUninstallEntry(target, added.Count);
        progress.Report(100);
    }

    /// <summary>
    /// Removes exactly what the install added: the files in the manifest, then the folders that became
    /// empty, then the shortcuts and the uninstall entry. A runtime the app borrowed is not in the
    /// manifest, so it is never touched. Leaves AppData alone.
    /// </summary>
    public void Uninstall(IProgress<int> progress)
    {
        RemoveShortcuts();
        progress.Report(30);
        RemoveUninstallEntry();
        progress.Report(60);

        var target = InstallDirectory;

        if (Directory.Exists(target))
        {
            var manifest = ReadManifest(target);

            if (manifest is null)
            {
                // An install from before the manifest existed: the folder is all the installer added.
                Directory.Delete(target, recursive: true);
            }
            else
            {
                foreach (var path in manifest.RemovalPaths(target))
                {
                    TryDeleteFile(path);
                }

                PruneEmptyFolders(target);
            }
        }

        progress.Report(100);
    }

    private static InstallManifest? ReadManifest(string installDirectory)
    {
        var path = Path.Combine(installDirectory, InstallManifest.FileName);

        return File.Exists(path) ? InstallManifest.Deserialize(File.ReadAllText(path)) : null;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A file held open is reported by the folder not being empty; it is not worth failing over.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void PruneEmptyFolders(string root)
    {
        foreach (var directory in Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(path => path.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }

        if (Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any())
        {
            Directory.Delete(root);
        }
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
