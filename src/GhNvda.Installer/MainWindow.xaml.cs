using System.IO;
using System.Windows;
using System.Windows.Automation;
using GhNvda.Contracts.Localization;

namespace GhNvda.Installer;

/// <summary>
/// The installer window. Arabic, right-to-left, keyboard first: three buttons in the tab order, the
/// status in a read-only field that is also a polite live region, and a progress bar that reports its
/// value. Everything it says comes from the catalog, like the app.
/// </summary>
public partial class MainWindow : Window
{
    private readonly InstallEngine _engine;
    private readonly bool _uninstallMode;

    /// <summary>Creates the window in install mode, or in uninstall mode when the argument asks for it.</summary>
    public MainWindow(bool uninstallMode)
    {
        InitializeComponent();

        _uninstallMode = uninstallMode;
        _engine = new InstallEngine(Path.Combine(AppContext.BaseDirectory, "payload"));

        Localize();
        Wire();
    }

    private void Localize()
    {
        Title = Ar.Install.Title;
        TitleText.Text = Ar.Install.Title;
        BodyText.Text = Ar.Install.Body;
        PathLabel.Text = Ar.Install.PathLabel;
        PathBox.Text = InstallEngine.InstallDirectory;

        AutomationProperties.SetName(PathBox, Ar.Install.PathLabel);
        AutomationProperties.SetName(StatusBox, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(Progress, Ar.A11y.Progress.Bar);

        InstallButton.Content = Ar.Install.Action.Install;
        AutomationProperties.SetName(InstallButton, Ar.Install.Action.Install);

        UninstallButton.Content = Ar.Install.Action.Uninstall;
        AutomationProperties.SetName(UninstallButton, Ar.Install.Action.Uninstall);

        CloseButton.Content = Ar.Install.Action.Close;
        AutomationProperties.SetName(CloseButton, Ar.Install.Action.Close);

        ShowStatus(Ar.Install.SettingsNote);
        InstallButton.IsEnabled = !_uninstallMode;
        UninstallButton.IsEnabled = InstallEngine.IsInstalled();
        InstallButton.Focus();
    }

    private void Wire()
    {
        InstallButton.Click += (_, _) => Run(install: true);
        UninstallButton.Click += (_, _) => Run(install: false);
        CloseButton.Click += (_, _) => Close();
    }

    private void Run(bool install)
    {
        SetBusy(true);

        var progress = new Progress<int>(percent =>
        {
            Progress.Value = percent;
            AutomationProperties.SetHelpText(Progress, Strings.Format(Ar.Install.Progress, percent));
        });

        try
        {
            if (install)
            {
                _engine.Install(progress);
                ShowStatus(Ar.Install.Done);
            }
            else
            {
                _engine.Uninstall(progress);
                ShowStatus(Ar.Install.UninstallDone);
            }
        }
        catch (Exception exception)
        {
            ShowStatus(Ar.Install.Failed + " " + exception.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        InstallButton.IsEnabled = !busy && !_uninstallMode;
        UninstallButton.IsEnabled = !busy && InstallEngine.IsInstalled();

        if (busy)
        {
            Progress.Value = 0;
            ShowStatus(Ar.Install.Working);
        }
    }

    private void ShowStatus(string text) => StatusBox.Text = text;
}
