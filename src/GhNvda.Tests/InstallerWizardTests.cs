using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Installation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The setup wizard's rules, checked without a window: the page order, which button each page offers and
/// whether it can be pressed, the point of no return, the scope's folder and hive, and the words the
/// pages say coming from the catalog. The wizard is the front of the engine, so these are the rules a
/// person meets before anything is written to disk.
/// </summary>
public class InstallerWizardTests
{
    [Fact]
    public void ThePagesComeInTheOrderAPersonExpects()
    {
        var wizard = new InstallWizard();

        Assert.Equal(WizardPage.Welcome, wizard.Page);

        wizard.Next();
        Assert.Equal(WizardPage.Scope, wizard.Page);

        wizard.Choose(InstallScope.CurrentUser);
        wizard.Next();
        Assert.Equal(WizardPage.Shortcuts, wizard.Page);

        wizard.Next();
        Assert.Equal(WizardPage.Progress, wizard.Page);

        wizard.Complete();
        Assert.Equal(WizardPage.Finish, wizard.Page);
    }

    [Fact]
    public void TheScopePageWillNotGoOnUntilTheScopeIsChosen()
    {
        var wizard = new InstallWizard();
        wizard.Next();

        Assert.Equal(WizardPage.Scope, wizard.Page);
        Assert.False(wizard.PrimaryEnabled);

        wizard.Next();
        Assert.Equal(WizardPage.Scope, wizard.Page);

        wizard.Choose(InstallScope.CurrentUser);
        Assert.True(wizard.PrimaryEnabled);

        wizard.Next();
        Assert.Equal(WizardPage.Shortcuts, wizard.Page);
    }

    [Fact]
    public void TheButtonsChangeWithThePage()
    {
        var wizard = new InstallWizard();

        // Welcome: forward and cancel, no back.
        Assert.Equal("Install.Wizard.Button.Next", wizard.PrimaryLabelKey);
        Assert.False(wizard.CanGoBack);
        Assert.True(wizard.CanCancel);

        wizard.Next();
        wizard.Choose(InstallScope.CurrentUser);
        wizard.Next();

        // Shortcuts: the action is install, and back is available.
        Assert.Equal("Install.Wizard.Button.Install", wizard.PrimaryLabelKey);
        Assert.True(wizard.CanGoBack);

        wizard.Next();

        // Progress: no primary button at all, and cancel is gone because the first write is happening.
        Assert.False(wizard.PrimaryVisible);
        Assert.False(wizard.CanCancel);
        Assert.False(wizard.CanGoBack);

        wizard.Complete();

        // Finish: the primary button is the finish action, and cancel has become close.
        Assert.Equal("Install.Wizard.Button.Finish", wizard.PrimaryLabelKey);
        Assert.Equal("Install.Wizard.Button.Close", wizard.CancelLabelKey);
        Assert.True(wizard.CanGoBack == false);
    }

    [Fact]
    public void CancelIsOnlyOfferedBeforeTheFirstWrite()
    {
        var wizard = new InstallWizard();

        wizard.Cancel();
        Assert.True(wizard.Cancelled);

        var second = new InstallWizard();
        second.Next();
        second.Choose(InstallScope.CurrentUser);
        second.Next();
        second.Next();

        Assert.True(second.InstallStarted);
        Assert.False(second.CanCancel);

        second.Cancel();
        Assert.False(second.Cancelled);
    }

    [Fact]
    public void TheShortcutsAreBothTickedAndTheRunBoxIsTickedAtTheEnd()
    {
        var wizard = new InstallWizard();

        Assert.True(wizard.DesktopShortcut);
        Assert.True(wizard.StartMenuShortcut);
        Assert.True(wizard.RunApplication);

        wizard.SetShortcuts(desktop: true, startMenu: false);

        var options = wizard.Options();
        Assert.True(options.DesktopShortcut);
        Assert.False(options.StartMenuShortcut);
    }

    [Fact]
    public void EachScopeGetsItsOwnFolderAndItsOwnElevationAnswer()
    {
        var perUser = new InstallOptions(InstallScope.CurrentUser, true, true);
        var allUsers = new InstallOptions(InstallScope.AllUsers, true, true);

        Assert.Equal(InstallerPaths.PerUserInstallDirectory, perUser.InstallDirectory);
        Assert.Equal(InstallerPaths.DefaultInstallDirectory, allUsers.InstallDirectory);
        Assert.False(perUser.NeedsElevation);
        Assert.True(allUsers.NeedsElevation);

        // The per-user folder is a Latin path under the user's own AppData, which is what lets it install
        // without administrator rights.
        Assert.True(InstallerPaths.IsLatinPath(perUser.InstallDirectory));
        Assert.EndsWith(InstallerPaths.ProductName, perUser.InstallDirectory, StringComparison.Ordinal);
        Assert.NotEqual(perUser.InstallDirectory, allUsers.InstallDirectory);
    }

    [Fact]
    public void TheProgressPageNamesTheStepThePercentageFallsIn()
    {
        var wizard = new InstallWizard();
        wizard.Next();
        wizard.Choose(InstallScope.AllUsers);
        wizard.Next();
        wizard.Next();

        wizard.Report(4);
        Assert.Equal("Install.Wizard.Step.Prepare", wizard.StepKey);

        wizard.Report(40);
        Assert.Equal("Install.Wizard.Step.Copy", wizard.StepKey);

        wizard.Report(90);
        Assert.Equal("Install.Wizard.Step.Shortcuts", wizard.StepKey);

        wizard.Report(97);
        Assert.Equal("Install.Wizard.Step.Register", wizard.StepKey);

        wizard.Report(100);
        Assert.Equal("Install.Wizard.Step.Done", wizard.StepKey);
    }

    [Fact]
    public void TheElevatedCopyOpensOnTheInstallItself()
    {
        var wizard = new InstallWizard();
        wizard.Resume(InstallScope.AllUsers, desktopShortcut: false, startMenuShortcut: true);

        Assert.Equal(WizardPage.Progress, wizard.Page);
        Assert.True(wizard.InstallStarted);
        Assert.False(wizard.CanCancel);

        var options = wizard.Options();
        Assert.Equal(InstallScope.AllUsers, options.Scope);
        Assert.False(options.DesktopShortcut);
        Assert.True(options.StartMenuShortcut);
    }

    [Fact]
    public void EveryPageAndButtonSaysSomethingFromTheCatalog()
    {
        var wizard = new InstallWizard();
        var keys = new List<string>();

        for (var page = 0; page < 5; page++)
        {
            keys.Add(wizard.TitleKey);
            keys.Add(wizard.BodyKey);
            keys.Add(wizard.PrimaryLabelKey);
            keys.Add(wizard.CancelLabelKey);

            if (page == 0)
            {
                wizard.Next();
                wizard.Choose(InstallScope.CurrentUser);
            }
            else if (page < 4)
            {
                wizard.Next();
            }
        }

        keys.Add("Install.Wizard.Welcome.Product");
        keys.Add("Install.Wizard.Welcome.Note");
        keys.Add("Install.Wizard.Scope.CurrentUser");
        keys.Add("Install.Wizard.Scope.AllUsers");
        keys.Add("Install.Wizard.Scope.Note");
        keys.Add("Install.Wizard.Scope.NoteCurrentUser");
        keys.Add("Install.Wizard.Scope.NoteAllUsers");
        keys.Add("Install.Wizard.Shortcuts.Desktop");
        keys.Add("Install.Wizard.Shortcuts.StartMenu");
        keys.Add("Install.Wizard.Finish.Run");
        keys.Add("Install.Wizard.Finish.Path");
        keys.Add("Install.Wizard.NeedsElevation");

        foreach (var key in keys.Distinct(StringComparer.Ordinal))
        {
            Assert.False(string.IsNullOrWhiteSpace(Strings.Get(key)), key);
        }

        foreach (var step in new[] { 0, 40, 90, 97, 100 })
        {
            Assert.False(string.IsNullOrWhiteSpace(Strings.Get(InstallWizard.StepFor(step))));
        }
    }

    [Fact]
    public void TheWizardIsAFrontAndTheEngineStillWritesTheUninstallEntryItAlwaysDid()
    {
        var engine = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "InstallEngine.cs"));

        // The two guarantees the engine keeps in both scopes: the entry points at the setup file copied in
        // under its fixed name, and the version it reports is the one the build wrote.
        Assert.Contains("InstallerPaths.SetupPath(installDirectory)", engine, StringComparison.Ordinal);
        Assert.Contains("InstallerPaths.ProductVersion", engine, StringComparison.Ordinal);

        // The hive follows the scope, and nothing else about the entry changes with it.
        Assert.Contains("Registry.LocalMachine : Registry.CurrentUser", engine, StringComparison.Ordinal);
    }
}
