using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Automation;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Installation;

namespace GhNvda.Installer;

/// <summary>
/// The setup wizard's window. It is the same single-file setup program as before: the pages gather the
/// scope and the shortcuts, then hand them to the engine, which still does the installing the way it
/// always did. Everything the window says comes from the catalog, and every rule about which page shows
/// and which button works lives in <see cref="InstallWizard"/>, so it is tested without a desktop.
///
/// With --uninstall it is the uninstall front instead: one page, the entry the scope put on the machine,
/// and a button that removes it.
/// </summary>
public partial class MainWindow : Window
{
    private readonly bool _uninstallMode;
    private readonly InstallWizard _wizard = new();
    private bool _installing;

    /// <summary>Creates the window in install mode, or in uninstall mode when the argument asks for it.</summary>
    public MainWindow(bool uninstallMode, InstallOptions? resumed = null)
    {
        InitializeComponent();

        _uninstallMode = uninstallMode;

        Localize();
        Wire();
        ShowPage();

        if (_uninstallMode)
        {
            BeginUninstall();
            return;
        }

        if (resumed is not null)
        {
            // The elevated copy: the choices are settled, so the wizard opens on the install and starts it.
            _wizard.Resume(resumed.Scope, resumed.DesktopShortcut, resumed.StartMenuShortcut);
            ShowPage();
            StartInstall();
        }
    }

    private void Localize()
    {
        Title = _uninstallMode ? Ar.Install.Action.Uninstall : Ar.Install.Title;

        ProductText.Text = Ar.Install.Wizard.Welcome.Product;
        WelcomeNote.Text = Ar.Install.Wizard.Welcome.Note;

        CurrentUserOption.Content = Ar.Install.Wizard.Scope.CurrentUser;
        AllUsersOption.Content = Ar.Install.Wizard.Scope.AllUsers;
        ScopeNote.Text = Ar.Install.Wizard.Scope.Note;

        DesktopShortcutOption.Content = Ar.Install.Wizard.Shortcuts.Desktop;
        StartMenuShortcutOption.Content = Ar.Install.Wizard.Shortcuts.StartMenu;
        DesktopShortcutOption.IsChecked = _wizard.DesktopShortcut;
        StartMenuShortcutOption.IsChecked = _wizard.StartMenuShortcut;

        RunApplicationOption.Content = Ar.Install.Wizard.Finish.Run;
        RunApplicationOption.IsChecked = _wizard.RunApplication;

        AutomationProperties.SetName(Progress, Ar.A11y.Progress.Bar);
        AutomationProperties.SetName(StatusBox, Ar.A11y.Landmark.Status);

        CancelButton.Content = Strings.Get(_wizard.CancelLabelKey);
        AutomationProperties.SetName(CancelButton, Strings.Get(_wizard.CancelLabelKey));

        PrimaryButton.Focus();
    }

    private void Wire()
    {
        PrimaryButton.Click += (_, _) => Primary();
        BackButton.Click += (_, _) =>
        {
            _wizard.Back();
            ShowPage();
        };

        CancelButton.Click += (_, _) => Cancel();

        CurrentUserOption.Checked += (_, _) => Choose(InstallScope.CurrentUser);
        AllUsersOption.Checked += (_, _) => Choose(InstallScope.AllUsers);

        DesktopShortcutOption.Checked += (_, _) => ReadShortcuts();
        DesktopShortcutOption.Unchecked += (_, _) => ReadShortcuts();
        StartMenuShortcutOption.Checked += (_, _) => ReadShortcuts();
        StartMenuShortcutOption.Unchecked += (_, _) => ReadShortcuts();

        RunApplicationOption.Checked += (_, _) => _wizard.RunApplication = true;
        RunApplicationOption.Unchecked += (_, _) => _wizard.RunApplication = false;

        Closing += OnClosing;
    }

    private void Choose(InstallScope scope)
    {
        _wizard.Choose(scope);
        ScopeNote.Text = scope == InstallScope.AllUsers
            ? Strings.Format(Ar.Install.Wizard.Scope.NoteAllUsers, InstallerPaths.DefaultInstallDirectory)
            : Strings.Format(Ar.Install.Wizard.Scope.NoteCurrentUser, InstallerPaths.PerUserInstallDirectory);

        ShowPage();
    }

    private void ReadShortcuts()
    {
        _wizard.SetShortcuts(DesktopShortcutOption.IsChecked == true, StartMenuShortcutOption.IsChecked == true);
        ShowPage();
    }

    private void Primary()
    {
        if (_wizard.Page == WizardPage.Finish)
        {
            if (_wizard.RunApplication)
            {
                StartInstalledApp();
            }

            Close();
            return;
        }

        if (!_wizard.PrimaryEnabled)
        {
            return;
        }

        // The all-users scope needs administrator rights, and it asks for them here: at the moment the
        // choice is made and the install is about to begin, not when the setup program started.
        if (_wizard.Page == WizardPage.Scope && _wizard.Scope == InstallScope.AllUsers && !IsElevated())
        {
            if (RelaunchElevated())
            {
                Close();
                return;
            }

            StatusBox.Text = Ar.Install.Wizard.NeedsElevation;
        }

        _wizard.Next();
        ShowPage();

        if (_wizard.Page == WizardPage.Progress && !_installing)
        {
            StartInstall();
        }
    }

    private WizardPage? _lastFocusedPage;

    private void ShowPage()
    {
        WelcomePanel.Visibility = _wizard.Page == WizardPage.Welcome ? Visibility.Visible : Visibility.Collapsed;
        ScopePanel.Visibility = _wizard.Page == WizardPage.Scope ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsPanel.Visibility = _wizard.Page == WizardPage.Shortcuts ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = _wizard.Page == WizardPage.Progress ? Visibility.Visible : Visibility.Collapsed;
        FinishPanel.Visibility = _wizard.Page == WizardPage.Finish ? Visibility.Visible : Visibility.Collapsed;

        TitleText.Text = Strings.Get(_wizard.TitleKey);
        BodyText.Text = Strings.Get(_wizard.BodyKey);

        PrimaryButton.Visibility = _wizard.PrimaryVisible ? Visibility.Visible : Visibility.Collapsed;
        PrimaryButton.Content = Strings.Get(_wizard.PrimaryLabelKey);
        PrimaryButton.IsEnabled = _wizard.PrimaryEnabled;
        AutomationProperties.SetName(PrimaryButton, Strings.Get(_wizard.PrimaryLabelKey));

        BackButton.Visibility = _wizard.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Content = Ar.Install.Wizard.Button.Back;

        CancelButton.Content = Strings.Get(_wizard.CancelLabelKey);
        CancelButton.IsEnabled = _wizard.CanCancel || _wizard.Page == WizardPage.Finish;

        if (_wizard.Page == WizardPage.Finish)
        {
            InstallPathText.Text = Strings.Format(Ar.Install.Wizard.Finish.Path, _wizard.Options().InstallDirectory);
        }

        // Only move focus when actually switching pages so toggling radio buttons or checkboxes never
        // steals focus away from the control an NVDA user just activated.
        if (_lastFocusedPage != _wizard.Page)
        {
            _lastFocusedPage = _wizard.Page;
            PrimaryButton.Focus();
        }
    }

    private async void StartInstall()
    {
        _installing = true;
        ShowPage();

        var options = _wizard.Options();
        var progress = new Progress<int>(percent =>
        {
            _wizard.Report(percent);
            Progress.Value = _wizard.Percent;
            StepText.Text = _wizard.StepKey is { Length: > 0 } step ? Strings.Get(step) : string.Empty;
            AutomationProperties.SetHelpText(Progress, Strings.Format(Ar.Install.Progress, _wizard.Percent));
        });

        try
        {
            await Task.Run(() =>
            {
                using var payload = EmbeddedPayload.Open();
                var engine = new InstallEngine(payload.Directory);

                engine.Install(options, progress, plan =>
                    Dispatcher.BeginInvoke(new Action(() => StatusBox.Text = DescribePlan(plan))));
            }).ConfigureAwait(true);

            _wizard.Complete();
            Progress.Value = 100;
            StepText.Text = Strings.Get(InstallWizard.StepFor(100));
            StatusBox.Text = Ar.Install.Done;
        }
        catch (Exception exception)
        {
            _wizard.Fail();
            StatusBox.Text = DescribeFailure(exception);
            StepText.Text = Ar.Install.Failed;
        }
        finally
        {
            _installing = false;
            ShowPage();
        }
    }

    private void BeginUninstall()
    {
        TitleText.Text = Ar.Install.Action.Uninstall;
        BodyText.Text = Ar.Install.Body;
        StepText.Text = string.Empty;
        StatusBox.Text = Ar.Install.SettingsNote;

        PrimaryButton.Content = Ar.Install.Action.Uninstall;
        PrimaryButton.Visibility = Visibility.Visible;
        PrimaryButton.IsEnabled = true;
        PrimaryButton.Click += (_, _) => RunUninstall();

        BackButton.Visibility = Visibility.Collapsed;
        CancelButton.Content = Ar.Install.Action.Close;
        CancelButton.IsEnabled = true;

        ProgressPanel.Visibility = Visibility.Visible;
        PrimaryButton.Focus();
    }

    private void RunUninstall()
    {
        PrimaryButton.IsEnabled = false;

        var progress = new Progress<int>(percent =>
        {
            Progress.Value = percent;
            AutomationProperties.SetHelpText(Progress, Strings.Format(Ar.Install.Progress, percent));
        });

        try
        {
            // The scope is read from the machine, not asked for: the entry that exists is the install that
            // is there, and the uninstall string Windows runs carries the scope it was installed with.
            var options = InstalledOptions();
            new InstallEngine(AppContext.BaseDirectory).Uninstall(options, progress);
            StatusBox.Text = Ar.Install.UninstallDone;
        }
        catch (Exception exception)
        {
            StatusBox.Text = DescribeFailure(exception);
        }
        finally
        {
            CancelButton.Content = Ar.Install.Action.Close;
            CancelButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Which install is on this machine: the per-user one when its folder and its HKCU entry are there,
    /// and the all-users one otherwise. Read from the machine, because an uninstall cannot ask the user a
    /// question the machine already answered.
    /// </summary>
    private static InstallOptions InstalledOptions()
    {
        var perUser = new InstallOptions(InstallScope.CurrentUser, true, true);

        return File.Exists(InstallerPaths.ExecutablePath(perUser.InstallDirectory))
            ? perUser
            : InstallOptions.Default;
    }

    private void Cancel()
    {
        if (_wizard.Page == WizardPage.Finish || _installing)
        {
            Close();
            return;
        }

        _wizard.Cancel();
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // Closing during the install would leave half an install behind, so the close is refused while the
        // engine is writing. Cancel is offered before the first write, which is the page before this one.
        if (_installing)
        {
            e.Cancel = true;
        }
    }

    private void StartInstalledApp()
    {
        try
        {
            var executable = InstallerPaths.ExecutablePath(_wizard.Options().InstallDirectory);

            if (File.Exists(executable))
            {
                Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
            }
        }
        catch (Exception)
        {
            // A failed start is not a failed install: the shortcut and the Start menu entry still work.
        }
    }

    /// <summary>True when this process already has administrator rights.</summary>
    private static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);

            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts this setup program again with the same choices, asking Windows for elevation at that moment.
    /// The elevated copy opens on the install itself, because the scope and the shortcuts are settled.
    /// </summary>
    private bool RelaunchElevated()
    {
        var executable = Environment.ProcessPath;

        if (executable is null)
        {
            return false;
        }

        try
        {
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "--all-users"
                    + (_wizard.DesktopShortcut ? string.Empty : " --no-desktop")
                    + (_wizard.StartMenuShortcut ? string.Empty : " --no-startmenu"),
            };

            Process.Start(start);
            return true;
        }
        catch (Exception)
        {
            // The user declined the elevation prompt, or Windows refused it: the wizard stays open and says
            // that this scope needs administrator rights.
            return false;
        }
    }

    /// <summary>
    /// The Arabic sentence for the runtime decision, plus the note that says whether the runtime in use
    /// belongs to the machine or to the install folder. Every word is catalog text.
    /// </summary>
    private static string DescribePlan(InstallPlan plan)
    {
        var sentence = Strings.FormatKey(plan.MessageKey, plan.MessageArguments.ToArray());
        var note = plan.CopiesRuntime ? Ar.Install.Runtime.Note.Copied : Ar.Install.Runtime.Note.Borrowed;

        return sentence + " " + note;
    }

    /// <summary>
    /// A failure as an Arabic sentence. The engine throws catalog keys, so a known failure is shown as its
    /// sentence; anything else is the general sentence, and the detail stays out of the window because the
    /// installer is Arabic only.
    /// </summary>
    private static string DescribeFailure(Exception exception)
    {
        var message = exception.Message;

        return message.StartsWith("Install.", StringComparison.Ordinal)
            ? Strings.Get(message)
            : Ar.Install.Failed;
    }
}
