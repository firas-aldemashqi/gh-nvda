using System.IO;
using System.Windows;
using System.Windows.Automation;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Installation;

namespace GhNvda.Installer;

/// <summary>
/// The installer window. Arabic, right-to-left, keyboard first: three buttons in the tab order, the
/// status in a read-only field that is also a polite live region, and a progress bar that reports its
/// value. Everything it says comes from the catalog, like the app.
/// </summary>
public partial class MainWindow : Window
{
    private readonly bool _uninstallMode;

    /// <summary>Creates the window in install mode, or in uninstall mode when the argument asks for it.</summary>
    public MainWindow(bool uninstallMode)
    {
        InitializeComponent();

        _uninstallMode = uninstallMode;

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
                // The payload lives inside this executable. It is unpacked into a temporary folder of our
                // own, installed from there, and removed again in the finally below, whether the install
                // finishes, fails or is cancelled.
                using var payload = EmbeddedPayload.Open();
                var engine = new InstallEngine(payload.Directory);

                // The plan is said before anything is copied: which runtime was found, and whether the
                // app will use it or carry its own into the install folder.
                engine.Install(progress, plan => ShowStatus(DescribePlan(plan)));
                ShowStatus(Ar.Install.Done);
            }
            else
            {
                new InstallEngine(AppContext.BaseDirectory).Uninstall(progress);
                ShowStatus(Ar.Install.UninstallDone);
            }
        }
        catch (Exception exception)
        {
            ShowStatus(DescribeFailure(exception));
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

    private void ShowStatus(string text) => StatusBox.Text = text;
}
