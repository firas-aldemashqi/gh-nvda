namespace GhNvda.Services.Installation;

/// <summary>The pages of the setup wizard, in the order they are shown.</summary>
public enum WizardPage
{
    /// <summary>What this is, and one sentence about it.</summary>
    Welcome,

    /// <summary>This account only, or everyone on the machine.</summary>
    Scope,

    /// <summary>The desktop and Start menu shortcuts.</summary>
    Shortcuts,

    /// <summary>The install itself, with the step it is on named in words.</summary>
    Progress,

    /// <summary>Done, with the box that runs the app.</summary>
    Finish,
}

/// <summary>
/// The wizard's state machine: which page is showing, which buttons are offered and whether they can be
/// pressed, and what the engine is handed when the user presses install. It holds no window and makes no
/// Windows call, so every rule below is tested without a desktop:
///
///   the install action is unavailable until the scope page's choice is made;
///   the progress page offers cancel only until the first write, and the first write is the install;
///   the last page turns the primary button into the finish action.
/// </summary>
public sealed class InstallWizard
{
    private static readonly WizardPage[] Order =
    {
        WizardPage.Welcome,
        WizardPage.Scope,
        WizardPage.Shortcuts,
        WizardPage.Progress,
        WizardPage.Finish,
    };

    /// <summary>The page showing now.</summary>
    public WizardPage Page { get; private set; } = WizardPage.Welcome;

    /// <summary>The scope the user picked, or null while the scope page has no choice yet.</summary>
    public InstallScope? Scope { get; private set; }

    /// <summary>Whether a desktop shortcut is created. Ticked by default.</summary>
    public bool DesktopShortcut { get; private set; } = true;

    /// <summary>Whether a Start menu shortcut is created. Ticked by default.</summary>
    public bool StartMenuShortcut { get; private set; } = true;

    /// <summary>Whether the finish page runs the app. Ticked by default.</summary>
    public bool RunApplication { get; set; } = true;

    /// <summary>How far the install has got, 0 to 100.</summary>
    public int Percent { get; private set; }

    /// <summary>True once the engine has been handed the install, which is the point of no return.</summary>
    public bool InstallStarted { get; private set; }

    /// <summary>True when the install finished without a failure.</summary>
    public bool Installed { get; private set; }

    /// <summary>True when the engine reported a failure.</summary>
    public bool Failed { get; private set; }

    /// <summary>True when the user closed the wizard before the first write.</summary>
    public bool Cancelled { get; private set; }

    /// <summary>The catalog key of the step the install is on, for the progress page.</summary>
    public string? StepKey { get; private set; }

    /// <summary>The page's title, as a catalog key.</summary>
    public string TitleKey => Page switch
    {
        WizardPage.Welcome => "Install.Wizard.Welcome.Title",
        WizardPage.Scope => "Install.Wizard.Scope.Title",
        WizardPage.Shortcuts => "Install.Wizard.Shortcuts.Title",
        WizardPage.Progress => "Install.Wizard.Progress.Title",
        _ => "Install.Wizard.Finish.Title",
    };

    /// <summary>The page's one explanatory sentence, as a catalog key.</summary>
    public string BodyKey => Page switch
    {
        WizardPage.Welcome => "Install.Wizard.Welcome.Body",
        WizardPage.Scope => "Install.Wizard.Scope.Body",
        WizardPage.Shortcuts => "Install.Wizard.Shortcuts.Body",
        WizardPage.Progress => "Install.Wizard.Progress.Body",
        _ => "Install.Wizard.Finish.Body",
    };

    /// <summary>The primary button's label, as a catalog key: next, install, or finish.</summary>
    public string PrimaryLabelKey => Page switch
    {
        WizardPage.Shortcuts => "Install.Wizard.Button.Install",
        WizardPage.Finish => "Install.Wizard.Button.Finish",
        _ => "Install.Wizard.Button.Next",
    };

    /// <summary>True when the primary button is shown at all. The progress page has none.</summary>
    public bool PrimaryVisible => Page != WizardPage.Progress;

    /// <summary>
    /// True when the primary button can be pressed. The scope page is the one page whose choice has to be
    /// made first, so its next button starts unavailable.
    /// </summary>
    public bool PrimaryEnabled => Page switch
    {
        WizardPage.Scope => Scope is not null,
        WizardPage.Progress => false,
        _ => true,
    };

    /// <summary>True when the back button is shown and can be pressed.</summary>
    public bool CanGoBack => Page is WizardPage.Scope or WizardPage.Shortcuts;

    /// <summary>The cancel button's label, as a catalog key: cancel before the install, close after it.</summary>
    public string CancelLabelKey => Page == WizardPage.Finish
        ? "Install.Wizard.Button.Close"
        : "Install.Wizard.Button.Cancel";

    /// <summary>
    /// True while the user can still stop: everything before the first write. Once the engine has started
    /// there is a folder and a manifest on disk, and a cancel would leave half of an install behind.
    /// </summary>
    public bool CanCancel => !InstallStarted && !Installed;

    /// <summary>Records the scope the user chose.</summary>
    public void Choose(InstallScope scope)
    {
        Scope = scope;
    }

    /// <summary>Records the shortcut choices.</summary>
    public void SetShortcuts(bool desktop, bool startMenu)
    {
        DesktopShortcut = desktop;
        StartMenuShortcut = startMenu;
    }

    /// <summary>What the engine is handed when the install begins.</summary>
    public InstallOptions Options() => new(
        Scope ?? InstallScope.CurrentUser,
        DesktopShortcut,
        StartMenuShortcut);

    /// <summary>Moves one page forward. From the shortcuts page this is the step that starts the install.</summary>
    public void Next()
    {
        if (Page == WizardPage.Shortcuts)
        {
            InstallStarted = true;
        }

        if (!PrimaryEnabled && Page == WizardPage.Scope)
        {
            return;
        }

        var index = Array.IndexOf(Order, Page);

        if (index >= 0 && index < Order.Length - 1)
        {
            Page = Order[index + 1];
        }
    }

    /// <summary>Moves one page back, which is only possible before the install starts.</summary>
    public void Back()
    {
        if (!CanGoBack)
        {
            return;
        }

        var index = Array.IndexOf(Order, Page);

        if (index > 0)
        {
            Page = Order[index - 1];
        }
    }

    /// <summary>
    /// Picks up where an elevated copy of the setup program starts: the scope and the shortcuts were chosen
    /// in the copy the user started, so this one opens on the install itself.
    /// </summary>
    public void Resume(InstallScope scope, bool desktopShortcut, bool startMenuShortcut)
    {
        Choose(scope);
        SetShortcuts(desktopShortcut, startMenuShortcut);
        Page = WizardPage.Progress;
        InstallStarted = true;
        Report(0);
    }

    /// <summary>Records the install's progress, and names the step the percentage falls in.</summary>
    public void Report(int percent)
    {
        Percent = Math.Clamp(percent, 0, 100);
        StepKey = StepFor(Percent);
    }

    /// <summary>The install finished: the last page, and the box that runs the app.</summary>
    public void Complete()
    {
        Installed = true;
        Failed = false;
        Percent = 100;
        StepKey = null;
        Page = WizardPage.Finish;
    }

    /// <summary>The install failed. The progress page stays, so the failure is read where it happened.</summary>
    public void Fail()
    {
        Failed = true;
        Installed = false;
        StepKey = null;
    }

    /// <summary>The user closed the wizard before anything was written.</summary>
    public void Cancel()
    {
        if (!CanCancel)
        {
            return;
        }

        Cancelled = true;
    }

    /// <summary>
    /// The step a percentage belongs to. The engine reports one number, so the words come from the range
    /// the number falls in rather than from a callback the engine would have to know about.
    /// </summary>
    public static string StepFor(int percent) => percent switch
    {
        < 10 => "Install.Wizard.Step.Prepare",
        < 85 => "Install.Wizard.Step.Copy",
        < 95 => "Install.Wizard.Step.Shortcuts",
        < 100 => "Install.Wizard.Step.Register",
        _ => "Install.Wizard.Step.Done",
    };
}
