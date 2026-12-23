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
    public void Install(IProgress<int> progress, Action<InstallPlan>? planned = null) =>
        Install(InstallOptions.Default, progress, planned);

    /// <summary>
    /// The same install, for the scope and the shortcuts the wizard gathered. Everything the engine
    /// guarantees is unchanged: the plan is decided and said first, the runtimeconfig is checked before it
    /// is written, the previous manifest is reconciled, and the uninstall entry points at the setup file
    /// copied in under its fixed name. Only the folder and the hive follow the scope.
    /// </summary>
    public void Install(InstallOptions options, IProgress<int> progress, Action<InstallPlan>? planned = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!Directory.Exists(_payloadDirectory))
        {
            throw new InvalidOperationException(InstallerPaths.PayloadMissingKey);
        }

        var target = options.InstallDirectory;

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

        // Built and checked before a single file is copied: a config the host would refuse fails the
        // install with an Arabic sentence instead of leaving an install that cannot start.
        var preparedConfig = PrepareRuntimeConfig(plan);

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


        // The runtimeconfig is written here, and only a text that was already checked above is written:
        // one framework description, the desktop framework named, a version that is really there.
        if (preparedConfig is not null)
        {
            File.WriteAllText(Path.Combine(target, RuntimeConfigName), preparedConfig);

            if (!added.Contains(RuntimeConfigName, StringComparer.OrdinalIgnoreCase))
            {
                added.Add(RuntimeConfigName);
            }
        }

        progress.Report(90);

        // Installing over an older version: the previous manifest says what that install added. Anything
        // it added that this install does not is removed, so the old setup exe and a runtime the new
        // install borrows instead of carrying do not stay behind. Then the new manifest describes the
        // folder as it is now, which is what the next reinstall and the uninstall read.
        var previous = ReadManifest(target);

        if (previous is not null)
        {
            foreach (var stale in previous.StaleFiles(added))
            {
                TryDeleteFile(Path.GetFullPath(Path.Combine(target, stale)));
            }

            PruneEmptyFolders(target);
        }

        var manifest = new InstallManifest(plan.CopiesRuntime, added);
        File.WriteAllText(Path.Combine(target, InstallManifest.FileName), manifest.Serialize());

        // The uninstall entry points at an installer inside the install folder, so one has to be there:
        // the single-file release carries no separate installer to leave behind.
        // Copied in under the fixed setup name, never the release file's name: the uninstall entry points
        // at InstallerPaths.SetupPath, and a version in the file name would leave that entry pointing at
        // a file that is not there.
        var runningInstaller = Environment.ProcessPath;

        if (runningInstaller is not null && File.Exists(runningInstaller))
        {
            File.Copy(runningInstaller, InstallerPaths.SetupPath(target), overwrite: true);

            if (!added.Contains(InstallerPaths.SetupFileName, StringComparer.OrdinalIgnoreCase))
            {
                added.Add(InstallerPaths.SetupFileName);
            }
        }

        CreateShortcuts(InstallerPaths.ExecutablePath(target), target, options);
        RegisterAppUserModelId();
        progress.Report(95);
        WriteUninstallEntry(target, added.Count, options);
        progress.Report(100);
    }

    /// <summary>
    /// Removes exactly what the install added: the files in the manifest, then the folders that became
    /// empty, then the shortcuts and the uninstall entry. A runtime the app borrowed is not in the
    /// manifest, so it is never touched. Leaves AppData alone.
    /// </summary>
    public void Uninstall(IProgress<int> progress) => Uninstall(InstallOptions.Default, progress);

    /// <summary>Removes the install the given scope put on this machine.</summary>
    public void Uninstall(InstallOptions options, IProgress<int> progress)
    {
        ArgumentNullException.ThrowIfNull(options);

        RemoveShortcuts();
        RemoveAppUserModelId();
        progress.Report(30);
        RemoveUninstallEntry(options);
        progress.Report(60);

        var target = options.InstallDirectory;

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

    /// <summary>
    /// The runtimeconfig this install has to write, or null when the file that was copied is the right one
    /// as published. Either way the text is checked against the schema the host enforces, before anything
    /// reaches the install folder.
    ///
    /// Borrowing: the app's own published config is the base, its desktop entry is set to the version found
    /// on the machine, and exactly one of <c>framework</c>/<c>frameworks</c>/<c>includedFrameworks</c> is
    /// left in the file. A file carrying both is one the host refuses, which is how v0.2.1 installed and
    /// never appeared.
    ///
    /// Carrying: the self-contained publish's own config is kept, because the SDK wrote it from the files in
    /// the same folder. It is still checked, since a payload assembled by something else could carry a
    /// config the host refuses.
    /// </summary>
    private string? PrepareRuntimeConfig(InstallPlan plan)
    {
        if (plan.CopiesRuntime)
        {
            var carried = RuntimePayload.ReadVersion(RuntimePayloadDirectory);
            var published = Path.Combine(RuntimePayloadDirectory, RuntimeConfigName);

            if (File.Exists(published))
            {
                RequireUsable(File.ReadAllText(published), null, null, carried?.Major);
                return null;
            }

            // A payload with no config is not a self-contained publish. Fall back to writing one, but still
            // from the version read out of the runtime that is actually there.
            var standalone = InstallPlanner.StandaloneRuntimeConfig(
                RuntimePayload.Format(carried ?? throw new InvalidOperationException(RuntimePayload.UnreadableVersionKey)));

            RequireUsable(standalone, null, null, carried?.Major);
            return standalone;
        }

        // Borrowing: the file names the runtime that was actually found on the machine, so the runtimeconfig
        // describes the runtime the app will use rather than an assumed one.
        var borrowed = RuntimePayload.Format(DotnetDesktopRuntime.Detect().Version);

        if (borrowed.Length == 0)
        {
            return null;
        }

        var source = Path.Combine(AppPayload, RuntimeConfigName);
        var original = File.Exists(source) ? File.ReadAllText(source) : string.Empty;

        var rewritten = RuntimePayload.RewriteForRuntime(original, borrowed, carry: false)
            ?? InstallPlanner.BorrowedRuntimeConfig(borrowed);

        RequireUsable(rewritten, borrowed, DotnetDesktopRuntime.InstalledFrameworkVersions(), null);
        return rewritten;
    }

    /// <summary>
    /// Throws the catalog key of the Arabic sentence that says why a config cannot be written, so the window
    /// shows a reason in the user's language instead of an app that never opens.
    /// </summary>
    private static void RequireUsable(
        string runtimeConfig,
        string? expectedVersion,
        IReadOnlyDictionary<string, IReadOnlyList<Version>>? installed,
        int? requiredMajor)
    {
        var check = RuntimePayload.Check(runtimeConfig, expectedVersion, installed, requiredMajor);

        if (!check.IsValid)
        {
            throw new InvalidOperationException(check.ErrorKey);
        }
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

    /// <summary>
    /// Creates the shortcuts the user ticked. An all-users install writes them where every account sees
    /// them; a per-user install writes them in the user's own Desktop and Start menu, which is the same
    /// place Windows puts a shortcut a person made themselves.
    /// </summary>
    private static void CreateShortcuts(string executable, string workingDirectory, InstallOptions options)
    {
        var programs = options.Scope == InstallScope.AllUsers
            ? Environment.SpecialFolder.CommonPrograms
            : Environment.SpecialFolder.Programs;
        var desktop = options.Scope == InstallScope.AllUsers
            ? Environment.SpecialFolder.CommonDesktopDirectory
            : Environment.SpecialFolder.DesktopDirectory;

        if (options.StartMenuShortcut)
        {
            // The Start menu shortcut carries the AppUserModelID: Windows will not show a toast from an
            // unpackaged app unless the shortcut the user starts it from is the one that names it.
            CreateShortcut(ShortcutPath(programs), executable, workingDirectory, appUserModelId: InstallerPaths.AppUserModelId);
        }

        if (options.DesktopShortcut)
        {
            CreateShortcut(ShortcutPath(desktop), executable, workingDirectory, appUserModelId: null);
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string? appUserModelId)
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

        if (!string.IsNullOrEmpty(appUserModelId))
        {
            link.Arguments = string.Empty;
            link.IconLocation = targetPath + ",0";
        }

        link.Save();
    }

    private static string ShortcutPath(Environment.SpecialFolder folder) =>
        Path.Combine(Environment.GetFolderPath(folder), InstallerPaths.ProductName + ".lnk");

    /// <summary>Removes a shortcut wherever either scope could have put it, so a reinstall leaves none behind.</summary>
    private static void RemoveShortcuts()
    {
        foreach (var folder in new[]
        {
            Environment.SpecialFolder.CommonPrograms,
            Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.Programs,
            Environment.SpecialFolder.DesktopDirectory,
        })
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

    /// <summary>
    /// Registers the AppUserModelID for this user. An unpackaged app has no identity of its own, so
    /// Windows needs this key, and the Start menu shortcut, before it will show a toast from it.
    /// The app itself only raises the notification.
    /// </summary>
    private static void RegisterAppUserModelId()
    {
        using var key = Registry.CurrentUser.CreateSubKey(InstallerPaths.AppUserModelIdKeyPath);

        key?.SetValue("DisplayName", InstallerPaths.ProductName);
    }

    private static void RemoveAppUserModelId()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(InstallerPaths.AppUserModelIdKeyPath, throwOnMissingSubKey: false);
        }
        catch (SecurityException)
        {
            // A key that cannot be removed does not fail an uninstall; the folder and shortcuts matter more.
        }
    }

    /// <summary>
    /// Writes the entry that puts the app in Windows settings. The hive follows the scope: HKLM for an
    /// all-users install, HKCU for one account, which is the entry that account can remove without
    /// elevation. Everything the entry says is the same in both.
    /// </summary>
    private static void WriteUninstallEntry(string installDirectory, int fileCount, InstallOptions options)
    {
        var hive = options.Scope == InstallScope.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;

        using var key = hive.CreateSubKey(InstallerPaths.UninstallKeyPath)
            ?? throw new InvalidOperationException("The uninstall key could not be written.");

        var executable = InstallerPaths.ExecutablePath(installDirectory);
        var installer = InstallerPaths.SetupPath(installDirectory);

        key.SetValue("DisplayName", InstallerPaths.ProductName);

        // The version comes from the build, which takes it from Directory.Build.props: one number, one place.
        key.SetValue("DisplayVersion", InstallerPaths.ProductVersion);
        key.SetValue("Publisher", InstallerPaths.ProductName);
        key.SetValue("InstallLocation", installDirectory);
        key.SetValue("DisplayIcon", executable);
        key.SetValue("UninstallString", "\"" + installer + "\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", fileCount * 64, RegistryValueKind.DWord);
    }

    private static void RemoveUninstallEntry(InstallOptions options)
    {
        var hive = options.Scope == InstallScope.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;

        try
        {
            hive.DeleteSubKeyTree(InstallerPaths.UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch (SecurityException)
        {
            throw new InvalidOperationException("The uninstall entry could not be removed without elevation.");
        }
    }
}
