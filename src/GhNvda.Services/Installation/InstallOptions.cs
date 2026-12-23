namespace GhNvda.Services.Installation;

/// <summary>Who the install is for. The scope decides the folder, the hive and whether Windows asks for elevation.</summary>
public enum InstallScope
{
    /// <summary>This Windows account only: a folder under the user's own AppData, and an entry under HKCU.</summary>
    CurrentUser,

    /// <summary>Everyone on the machine: Program Files, an entry under HKLM, and administrator rights.</summary>
    AllUsers,
}

/// <summary>
/// What the wizard gathered before the engine runs: the scope, and which shortcuts to create. The engine
/// takes it as one value, so nothing about the install is decided twice or read from the registry twice.
/// </summary>
public sealed record InstallOptions(InstallScope Scope, bool DesktopShortcut, bool StartMenuShortcut)
{
    /// <summary>What the installer did before the wizard existed: everyone, both shortcuts.</summary>
    public static InstallOptions Default { get; } = new(InstallScope.AllUsers, true, true);

    /// <summary>The folder this scope installs into.</summary>
    public string InstallDirectory => InstallerPaths.InstallDirectoryFor(Scope);

    /// <summary>True when this scope needs administrator rights before it can write anything.</summary>
    public bool NeedsElevation => Scope == InstallScope.AllUsers;
}
