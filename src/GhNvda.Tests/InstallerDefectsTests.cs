using System.IO;
using GhNvda.Services.Installation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The three defects found by reading the 0.2.4 installer, and the notification identity that depends on
/// the shortcut. Each one is held by a test that fails if the shape comes back.
/// </summary>
public class InstallerDefectsTests
{
    private static string Engine() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "InstallEngine.cs"));

    [Fact]
    public void TheUninstallEntryPointsAtTheFileTheInstallActuallyWrites()
    {
        var source = Engine();

        // The installer copies itself in under the fixed setup name, and the uninstall string uses the same
        // path. A release file name in either place is an entry that fails with a missing file.
        Assert.Contains("InstallerPaths.SetupPath(target)", source, StringComparison.Ordinal);
        Assert.Contains("InstallerPaths.SetupPath(installDirectory)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("GhNvda.Installer.exe", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Path.GetFileName(runningInstaller)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDisplayedVersionComesFromTheBuildAndNotFromAConstant()
    {
        // The one version lives in Directory.Build.props. The assembly takes it from there, and the
        // uninstall entry reads the assembly, so the Apps list cannot show a number nobody built.
        var props = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Directory.Build.props"));
        var version = System.Text.RegularExpressions.Regex.Match(props, "<Version>([^<]+)</Version>").Groups[1].Value;

        Assert.False(string.IsNullOrWhiteSpace(version));
        Assert.Equal(version, InstallerPaths.ProductVersion);
        Assert.DoesNotContain("\"0.1.0\"", Engine(), StringComparison.Ordinal);
        Assert.Contains("InstallerPaths.ProductVersion", Engine(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReinstallingRemovesWhatTheOldInstallAddedAndTheNewOneDoesNot()
    {
        // The previous install's manifest against the files this install writes.
        var previous = new InstallManifest(
            true,
            new[] { "GhNvda.App.dll", "GhNvda-Setup-0.2.1-win-x64.exe", "runtime\\coreclr.dll", "runtime\\hostfxr.dll" });

        var current = new[] { "GhNvda.App.dll", "GhNvda-Setup.exe" };

        var stale = previous.StaleFiles(current);

        // The old setup exe and the runtime this install does not carry go; what it writes stays.
        Assert.Contains("GhNvda-Setup-0.2.1-win-x64.exe", stale);
        Assert.Contains("runtime\\coreclr.dll", stale);
        Assert.Contains("runtime\\hostfxr.dll", stale);
        Assert.DoesNotContain("GhNvda.App.dll", stale);
        Assert.DoesNotContain("GhNvda-Setup.exe", stale);

        // And the engine actually does it, before it writes the manifest that describes the folder now.
        var source = Engine();
        var reconcileAt = source.IndexOf("previous.StaleFiles(added)", StringComparison.Ordinal);
        var writeAt = source.IndexOf("new InstallManifest(plan.CopiesRuntime, added)", StringComparison.Ordinal);

        Assert.True(reconcileAt > 0, "the install never reconciles with the previous manifest");
        Assert.True(writeAt > 0);
        Assert.True(reconcileAt < writeAt, "the new manifest is written before the old install's files are removed");
    }

    [Fact]
    public void TheNotificationIdentityIsRegisteredByTheInstallerAndRemovedWithIt()
    {
        var source = Engine();

        Assert.False(string.IsNullOrWhiteSpace(InstallerPaths.AppUserModelId));
        Assert.True(InstallerPaths.IsLatinPath(InstallerPaths.AppUserModelId));

        // An unpackaged app has no identity of its own: the installer registers the id for this user and
        // takes it away again on uninstall. The app only raises the toast.
        Assert.Contains("RegisterAppUserModelId()", source, StringComparison.Ordinal);
        Assert.Contains("RemoveAppUserModelId()", source, StringComparison.Ordinal);
        Assert.Contains("InstallerPaths.AppUserModelIdKeyPath", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSetupNameIsStableAndLatin()
    {
        Assert.Equal("GhNvda-Setup.exe", InstallerPaths.SetupFileName);
        Assert.True(InstallerPaths.IsLatinPath(InstallerPaths.SetupFileName));
        Assert.EndsWith(InstallerPaths.SetupFileName, InstallerPaths.SetupPath(@"C:\Program Files\GhNvda"), StringComparison.Ordinal);
    }
}
