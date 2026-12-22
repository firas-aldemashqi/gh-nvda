using System.Windows;
using GhNvda.App.Composition;
using GhNvda.App.Screens.SignIn;
using GhNvda.App.Shell;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services;

namespace GhNvda.App;

/// <summary>
/// Application entry point. Builds the services once, checks the Windows version, then shows the
/// sign-in screen inside the single main window. Signing in swaps the window's content for the shell,
/// so the app always has exactly one window and one place that owns focus.
/// </summary>
public partial class App : Application
{
    private AppServices? _services;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppPaths.EnsureCreated();
        var services = AppServices.Create();
        _services = services;

        if (!IsSupportedWindows())
        {
            MessageBox.Show(
                Ar.Error.WindowsUnsupported.Body,
                Ar.Error.WindowsUnsupported.Title,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        services.Logger.Info(LogOperations.AppStartup, LogMessages.AppStarted);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        ShowSignIn(window, services);

        // Test hook, placeholder builds only: opens the demo session so the CI job can photograph the
        // shell without a mouse. It is not a feature and it disappears with the placeholder services.
        if (e.Args.Contains("--demo") && services.SignIn.SupportsDemoSession)
        {
            _ = EnterDemoAsync(window, services);
        }
    }

    private static async Task EnterDemoAsync(MainWindow window, AppServices services)
    {
        var result = await services.SignIn.EnterDemoAsync(CancellationToken.None).ConfigureAwait(true);

        if (result.Account is { } account)
        {
            ShowShell(window, services, account);
        }
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Logger.Info(LogOperations.AppStartup, LogMessages.AppStopped);
        base.OnExit(e);
    }

    // Windows 10 1809 is the floor: UI Automation notifications, which carry every spoken result,
    // need 1709 or newer, and 1809 is the oldest build still in support when this was written.
    private static bool IsSupportedWindows() => Environment.OSVersion.Version.Build >= 17763;

    private static void ShowSignIn(MainWindow window, AppServices services)
    {
        var view = new SignInView(services);
        view.SignedIn += account => ShowShell(window, services, account);
        window.RootHost.Content = view;
        view.FocusFirstElement();
    }

    private static void ShowShell(MainWindow window, AppServices services, AccountInfo account)
    {
        var shell = new ShellView(services, account);
        window.RootHost.Content = shell;
        shell.FocusFirstRegion();
    }
}
