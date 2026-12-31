using System.IO;
using System.Windows;
using System.Windows.Threading;
using GhNvda.App.Accessibility;
using GhNvda.App.Composition;
using GhNvda.App.Screens.SignIn;
using GhNvda.App.Shell;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services;

namespace GhNvda.App;

/// <summary>
/// Application entry point. Records that startup was reached, sets the app's direction and language,
/// builds the services once, checks the Windows version, then shows the sign-in screen inside the single
/// main window.
///
/// Nothing in here is allowed to die silently. The first statement writes a marker line, every stage after
/// it writes another, and a failure at any point is written to a file in the user's AppData and shown as an
/// Arabic dialog. A WinExe that throws before its window exists has no console to complain to, which is why
/// a person otherwise sees nothing at all.
/// </summary>
public partial class App : Application
{
    private const string StartupStage = "onStartup";

    private static string? _layoutReportPath;

    private AppServices? _services;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        // First, before anything that can fail: the process reached our code at all.
        StartupDiagnostics.WriteMarker("startup reached");

        base.OnStartup(e);

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Fail(args.ExceptionObject as Exception ?? new InvalidOperationException("an unknown failure"), "unhandled");

        DispatcherUnhandledException += (_, args) =>
        {
            Fail(args.Exception, "dispatcher");
            args.Handled = true;
            Shutdown(1);
        };

        try
        {
            StartupDiagnostics.WriteMarker("handlers installed");

            // The diagnostic switch: writes what the app found and stops. Nothing is shown, so it works even
            // when the window cannot be created, which is exactly when it is needed.
            if (e.Args.Contains("--diagnose"))
            {
                WriteDiagnostics();
                Shutdown(0);
                return;
            }

            // Before anything is created: the UI language, the culture and the WPF text default.
            Rtl.Apply();
            StartupDiagnostics.WriteMarker("direction and culture applied");

            AppPaths.EnsureCreated();
            StartupDiagnostics.WriteMarker("app data folders ready");

            // --sample-data is the sample session: the same screens over fixed rows instead of GitHub, so a
            // screenshot shows what a list looks like with rows in it. The status bar says so on every
            // screen, and nothing in that session reaches the network or is saved.
            var sampleData = e.Args.Contains("--sample-data");
            var services = AppServices.Create(sampleData);
            _services = services;
            StartupDiagnostics.WriteMarker("services built");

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

            _layoutReportPath = ReadLayoutReportPath(e.Args);

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            StartupDiagnostics.WriteMarker("main window shown");

            // A Windows notification that the user activates opens the app on that notification. The
            // handler arrives on a background thread, so it is dispatched to the window's own thread.
            services.Toasts.Activated += notificationId => OnToastActivated(window, services, notificationId);

            var requestedSection = ReadSection(e.Args);
            var isDemoOrSample = (e.Args.Contains("--demo") || sampleData) && services.SignIn.SupportsDemoSession;

            if (isDemoOrSample)
            {
                ShowSignIn(window, services);
                StartupDiagnostics.WriteMarker("sign-in shown");
                _ = EnterDemoAsync(window, services, requestedSection);
            }
            else
            {
                // Restore a previously saved session automatically instead of forcing a new sign-in on
                // every launch. When no saved token exists (such as a clean first run or CI capture),
                // ShowSignIn opens immediately.
                _ = RestoreOrSignInAsync(window, services, requestedSection);
            }
        }
        catch (Exception exception)
        {
            Fail(exception, StartupStage);
            Shutdown(1);
        }
    }

    private static async Task RestoreOrSignInAsync(MainWindow window, AppServices services, string? section)
    {
        var restored = await services.SignIn.TryRestoreSessionAsync(CancellationToken.None).ConfigureAwait(true);

        if (restored.Account is { } account)
        {
            ShowShell(window, services, account, section);
            services.Announcer.Announce(Strings.Format(Ar.Auth.Session.Restored, Bidi.Isolate(account.DisplayLabel)));
            StartupDiagnostics.WriteMarker("session restored");
            return;
        }

        ShowSignIn(window, services, restored.Expired ? Ar.Auth.Session.Expired : null);
        StartupDiagnostics.WriteMarker("sign-in shown");
    }

    private static async Task EnterDemoAsync(MainWindow window, AppServices services, string? section)
    {
        var result = await services.SignIn.EnterDemoAsync(CancellationToken.None).ConfigureAwait(true);

        if (result.Account is { } account)
        {
            ShowShell(window, services, account, section);
        }
    }

    /// <summary>
    /// The section a screenshot run asks for: <c>--section search.results</c> or
    /// <c>--section=search.results</c>. Null when the switch is absent, which is every real launch.
    /// </summary>
    private static string? ReadSection(string[] args)
    {
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];

            if (argument.StartsWith("--section=", StringComparison.Ordinal))
            {
                return argument["--section=".Length..].Trim();
            }

            if (string.Equals(argument, "--section", StringComparison.Ordinal) && index + 1 < args.Length)
            {
                return args[index + 1].Trim();
            }
        }

        return null;
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _services?.StopWatching();
            _services?.Logger.Info(LogOperations.AppStartup, LogMessages.AppStopped);
        }
        catch (Exception exception)
        {
            StartupDiagnostics.WriteFailure(exception, "onExit");
        }

        base.OnExit(e);
    }

    // Windows 10 1809 is the floor: UI Automation notifications, which carry every spoken result,
    // need 1709 or newer, and 1809 is the oldest build still in support when this was written.
    private static bool IsSupportedWindows() => Environment.OSVersion.Version.Build >= 17763;

    private static void ShowSignIn(MainWindow window, AppServices services, string? notice = null)
    {
        var view = new SignInView(services);
        view.AnnouncementRequested += (_, request) =>
        {
            if (request.Priority == Contracts.Abstractions.AnnouncementPriority.Assertive)
            {
                services.Announcer.AnnounceError(request.ArabicText);
            }
            else
            {
                services.Announcer.Announce(request.ArabicText);
            }
        };
        view.SignedIn += account => ShowShell(window, services, account);
        window.RootHost.Content = view;
        view.FocusFirstElement();

        if (!string.IsNullOrWhiteSpace(notice))
        {
            view.ShowNotice(notice, assertive: true);
        }

        WriteLayoutReport(window);
    }

    private static void ShowShell(MainWindow window, AppServices services, AccountInfo account, string? section = null)
    {
        var shell = new ShellView(services, account);

        // The account panel can remove the account; when it does, the app is back to asking who it is
        // rather than sitting in a shell that has no token.
        shell.SignedOut += (_, _) => ShowSignIn(window, services);

        window.RootHost.Content = shell;
        shell.FocusFirstRegion();

        // A screenshot run names the section it wants; every other launch opens on the shell's own start
        // section, exactly as before. The layout report is rewritten on every navigation, so the file the
        // capture step reads always names the screen that is actually on the window.
        services.Navigation.CurrentChanged += (_, _) => WriteLayoutReport(window);

        if (section is { Length: > 0 } && !shell.OpenSection(section))
        {
            services.Logger.Warning(LogOperations.AppStartup, LogMessages.AppStarted, section);
        }

        // The background poll that turns a new GitHub notification into a Windows notification. It does
        // nothing for a demo session and nothing on a machine without the registered app identity.
        services.StartWatching(account);

        WriteLayoutReport(window);
    }

    /// <summary>
    /// Brings the window forward and opens it on one notification. Called when the user activates a
    /// Windows notification; when the app is still on the sign-in screen there is nothing to open yet, so
    /// it is only brought forward.
    /// </summary>
    private static void OnToastActivated(MainWindow window, AppServices services, string notificationId)
    {
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                if (window.WindowState == WindowState.Minimized)
                {
                    window.WindowState = WindowState.Normal;
                }

                window.Activate();

                if (window.RootHost.Content is ShellView shell)
                {
                    shell.ShowNotification(notificationId);
                }
            }
            catch (Exception exception)
            {
                services.Logger.Error(LogOperations.NotificationOpen, exception);
            }
        }));
    }

    /// <summary>
    /// The last resort. Writes the failure where a person can find it, says so in Arabic, and never shows
    /// the developer text: the exception belongs in the file, not on the screen.
    /// </summary>
    private static void Fail(Exception exception, string stage)
    {
        StartupDiagnostics.WriteMarker("failed at " + stage);
        var path = StartupDiagnostics.WriteFailure(exception, stage);

        try
        {
            var message = Ar.Error.Startup.Failed.Body;

            if (path is not null)
            {
                message = message + Environment.NewLine + Environment.NewLine + path;
            }

            MessageBox.Show(message, Ar.Error.Startup.Failed.Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception)
        {
            // A dialog that cannot be shown must not replace the failure that got us here.
        }
    }

    /// <summary>Writes the diagnostic report for <c>--diagnose</c> and returns the path it wrote.</summary>
    private static void WriteDiagnostics()
    {
        var baseDirectory = AppContext.BaseDirectory;
        var runtimeConfigPath = Path.Combine(baseDirectory, "GhNvda.App.runtimeconfig.json");
        var runtimeConfig = File.Exists(runtimeConfigPath) ? File.ReadAllText(runtimeConfigPath) : "(missing)";
        var installed = GhNvda.Services.Installation.DotnetDesktopRuntime.Installed()
            .Select(entry => GhNvda.Services.Installation.DotnetDesktopRuntime.Format(entry.Version))
            .ToList();

        var report = StartupDiagnostics.BuildReport(
            baseDirectory,
            installed,
            runtimeConfig,
            Environment.GetEnvironmentVariable("DOTNET_ROOT"));

        StartupDiagnostics.TryWrite(StartupDiagnostics.ReportFileName, report);
    }

    /// <summary>
    /// Reads <c>--layout-report &lt;path&gt;</c>, the capture step's test hook. Returns null when the flag
    /// is absent, which is every ordinary run.
    /// </summary>
    private static string? ReadLayoutReportPath(string[] args)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], "--layout-report", StringComparison.Ordinal) && args[index + 1].Length > 0)
            {
                return args[index + 1];
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the report once the new content has been laid out, so the numbers are real. The hook is
    /// best effort: a report that cannot be written must never disturb the window the user is in.
    /// </summary>
    private static void WriteLayoutReport(Window window)
    {
        var path = _layoutReportPath;

        if (path is null)
        {
            return;
        }

        window.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() =>
            {
                try
                {
                    LayoutReport.Write(window, path);
                }
                catch (IOException)
                {
                    // The capture step reports a missing report; nothing here can help it.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }));
    }
}
