using GhNvda.Services.Installation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>The install path rule is a promise to the user: nothing under it may need an Arabic name.</summary>
public class InstallerPathsTests
{
    [Fact]
    public void TheDefaultDirectoryIsLatinAndUnderProgramFiles()
    {
        Assert.True(InstallerPaths.IsLatinPath(InstallerPaths.DefaultInstallDirectory));
        Assert.StartsWith(@"C:\Program Files\", InstallerPaths.DefaultInstallDirectory, StringComparison.Ordinal);
    }

    [Fact]
    public void AnArabicPathIsRefusedWithAReason()
    {
        var accepted = InstallerPaths.IsAcceptableInstallDirectory(@"C:\مشاريعي\GhNvda", out var problem);

        Assert.False(accepted);
        Assert.Equal("Install.PathNotLatin", problem);
    }

    [Fact]
    public void ALatinAbsolutePathIsAccepted()
    {
        Assert.True(InstallerPaths.IsAcceptableInstallDirectory(@"C:\Program Files\GhNvda", out var problem));
        Assert.Null(problem);
    }

    [Fact]
    public void ARelativePathIsRefused()
    {
        Assert.False(InstallerPaths.IsAcceptableInstallDirectory("GhNvda", out _));
    }

    [Fact]
    public void ShortcutsAndTheExecutableLiveWhereWindowsExpectsThem()
    {
        Assert.EndsWith("GhNvda.lnk", InstallerPaths.StartMenuShortcutPath(@"C:\ProgramData\Start"), StringComparison.Ordinal);
        Assert.EndsWith("GhNvda.lnk", InstallerPaths.DesktopShortcutPath(@"C:\Users\Public\Desktop"), StringComparison.Ordinal);
        Assert.EndsWith(InstallerPaths.ExecutableName, InstallerPaths.ExecutablePath(@"C:\Program Files\GhNvda"), StringComparison.Ordinal);
    }
}
