namespace GhNvda.Services;

/// <summary>
/// Every path the app writes to, in one place. Per-user only: nothing is written next to the
/// executable and nothing under Program Files, so an install never needs write access to its own folder.
/// The paths are Latin only, which keeps them out of trouble with tools that mishandle Arabic folders.
/// </summary>
public static class AppPaths
{
    /// <summary>The per-user folder for everything the app writes: %LOCALAPPDATA%\GhNvda.</summary>
    public static string LocalAppDataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GhNvda");

    /// <summary>Where the log files live.</summary>
    public static string LogDirectory { get; } = Path.Combine(LocalAppDataDirectory, "logs");

    /// <summary>The settings file.</summary>
    public static string SettingsFile { get; } = Path.Combine(LocalAppDataDirectory, "settings.json");

    /// <summary>
    /// Where the encrypted tokens live: one file per account, DPAPI-protected, per user. Never next to
    /// the executable, never in a shared folder, and never in plain text.
    /// </summary>
    public static string CredentialsDirectory { get; } = Path.Combine(LocalAppDataDirectory, "credentials");

    /// <summary>Creates the folders when they are missing. Never throws: a failure is reported by the caller.</summary>
    public static void EnsureCreated()
    {
        Directory.CreateDirectory(LocalAppDataDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(CredentialsDirectory);
    }
}
