using System.Windows;

namespace GhNvda.Installer;

/// <summary>
/// Starts the installer window. With --uninstall it opens in uninstall mode; both modes are the same
/// program, so one place knows the folder, the shortcuts and the registry entry.
/// </summary>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var uninstall = Array.Exists(e.Args, argument => string.Equals(argument, "--uninstall", StringComparison.OrdinalIgnoreCase));

        // The elevated copy is started with the choices the first copy gathered, so it opens on the install
        // itself instead of asking the same two questions again.
        var allUsers = Array.Exists(e.Args, argument => string.Equals(argument, "--all-users", StringComparison.OrdinalIgnoreCase));

        var resumed = allUsers
            ? new GhNvda.Services.Installation.InstallOptions(
                GhNvda.Services.Installation.InstallScope.AllUsers,
                !Array.Exists(e.Args, argument => string.Equals(argument, "--no-desktop", StringComparison.OrdinalIgnoreCase)),
                !Array.Exists(e.Args, argument => string.Equals(argument, "--no-startmenu", StringComparison.OrdinalIgnoreCase)))
            : null;

        var window = new MainWindow(uninstall, resumed);
        MainWindow = window;
        window.Show();
    }
}
