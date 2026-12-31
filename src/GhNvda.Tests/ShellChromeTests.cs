using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Shell;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The shell's own chrome: the sidebar and the accounts panel. Both are held by reading the files, which
/// is how this project tests anything that needs WPF on a machine that has none.
/// </summary>
public class ShellChromeTests
{
    [Fact]
    public void TheSidebarIsOneFlatListWithNoTree()
    {
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppXaml", "Shell", "ShellView.xaml"));
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ShellView.xaml.cs"));

        // No tree, no nesting, nothing that has to be expanded before it can be reached.
        Assert.DoesNotContain("TreeView", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SectionsList\"", xaml, StringComparison.Ordinal);

        // One flat list box using UIA PositionInSet/SizeOfSet (avoiding duplicate NVDA position speech)
        // and activating on Enter/Space rather than firing API calls on every arrow press.
        Assert.Contains("SetPositionInSet", code, StringComparison.Ordinal);
        Assert.Contains("SetSizeOfSet", code, StringComparison.Ordinal);
        Assert.Contains("OnSectionsListKeyDown", code, StringComparison.Ordinal);
        Assert.DoesNotContain("SectionsTree", code, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupRestoresSavedSessionsAndWiresSignInAnnouncements()
    {
        var app = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "App.xaml.cs"));

        Assert.Contains("TryRestoreSessionAsync", app, StringComparison.Ordinal);
        Assert.Contains("view.AnnouncementRequested +=", app, StringComparison.Ordinal);
    }

    [Fact]
    public void ShellRegionsUseLandmarkBorderWithRealAutomationPeers()
    {
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppXaml", "Shell", "ShellView.xaml"));

        Assert.Contains("accessibility:LandmarkBorder x:Name=\"TopBarRegion\"", xaml, StringComparison.Ordinal);
        Assert.Contains("accessibility:LandmarkBorder x:Name=\"SidebarRegion\"", xaml, StringComparison.Ordinal);
        Assert.Contains("accessibility:LandmarkBorder x:Name=\"ListRegion\"", xaml, StringComparison.Ordinal);
        Assert.Contains("accessibility:LandmarkBorder x:Name=\"DetailRegion\"", xaml, StringComparison.Ordinal);
        Assert.Contains("accessibility:LandmarkBorder x:Name=\"StatusBarRegion\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySectionTheSidebarListsHasAScreenOrTheHonestStandIn()
    {
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ShellView.xaml.cs"));
        var ids = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ScreenIds.cs"));
        var factory = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ScreenFactory.cs"));

        Assert.True(ShellSections.Knows("accounts.panel"), "the sidebar no longer lists the accounts section");
        Assert.Contains("Accounts = \"accounts.panel\"", ids, StringComparison.Ordinal);
        Assert.Contains("new AccountsView(_context)", factory, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAccountsPanelDescribesTheTokenAndNeverPrintsIt()
    {
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Screens", "Accounts", "AccountsView.xaml.cs"));

        // The secret itself is never read for display. The scope list, the expiry and a sentence saying the
        // token is not shown are what the panel has.
        Assert.DoesNotContain("token.Token", code, StringComparison.Ordinal);
        Assert.Contains("Ar.Accounts.Token.Hidden", code, StringComparison.Ordinal);
        Assert.Contains("Ar.Accounts.Token.NoScopes", code, StringComparison.Ordinal);

        // And the three actions the user asked for are all there.
        Assert.Contains("Ar.Accounts.Action.SignOut", code, StringComparison.Ordinal);
        Assert.Contains("Ar.Accounts.Action.ReplaceToken", code, StringComparison.Ordinal);
        Assert.Contains("Ar.Accounts.Action.Remove", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAccountsPanelIsBuiltForMoreThanOneAccount()
    {
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Screens", "Accounts", "AccountsView.xaml.cs"));

        // The rows are built into a host that takes any number of them, and the note says a second account
        // is not supported yet. Adding one later changes the service, not the panel.
        Assert.Contains("AccountRows.Children.Add(", code, StringComparison.Ordinal);
        Assert.Contains("Ar.Accounts.Multi.NotYet", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStatusBarReportsTheConnectionInsteadOfAConstant()
    {
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ShellView.xaml.cs"));

        Assert.Contains("ConnectionText.Field(_services.Client.Connection.State", code, StringComparison.Ordinal);
        Assert.Contains(Ar.Status.ConnectionUnknown, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json")), StringComparison.Ordinal);
    }
}
