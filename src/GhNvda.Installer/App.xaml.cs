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

        var window = new MainWindow(uninstall);
        MainWindow = window;
        window.Show();
    }
}
