using System.IO;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The two packaging facts that decide whether the release file works at all, pinned so they cannot be lost
/// again. Both were re-applied by hand twice, and both fail silently: a payload that is not embedded and an
/// installer that was only built, not published, produce a small file that looks like a release.
/// </summary>
public class PackagingTests
{
    [Fact]
    public void TheInstallerEmbedsThePayloadFromTheRepositoryRoot()
    {
        var project = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "GhNvda.Installer.csproj"));

        // A bare 'payload.zip' resolves against the project directory and never matches the file at the root.
        Assert.Contains(@"$(MSBuildThisFileDirectory)..\..\payload.zip", project, StringComparison.Ordinal);
        Assert.DoesNotContain("Include=\"payload.zip\"", project, StringComparison.Ordinal);
        Assert.Contains("LogicalName=\"GhNvda.Installer.payload.zip\"", project, StringComparison.Ordinal);
    }

    [Fact]
    public void AReleaseBuildWithoutThePayloadFailsInsteadOfShippingAnEmptyInstaller()
    {
        var project = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "GhNvda.Installer.csproj"));

        Assert.Contains("RequirePayload", project, StringComparison.Ordinal);
        Assert.Contains("<Error", project, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseScriptPublishesASelfContainedSingleFileWithCompression()
    {
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "make-release.ps1"));

        // A plain build ships the apphost and leaves the payload and the runtime in files beside it.
        Assert.Contains("PublishSingleFile=true", script, StringComparison.Ordinal);
        Assert.Contains("EnableCompressionInSingleFile=true", script, StringComparison.Ordinal);
        Assert.Contains("--self-contained true", script, StringComparison.Ordinal);
        Assert.Contains("IncludeNativeLibrariesForSelfExtract=true", script, StringComparison.Ordinal);

        // And the publish, not a build, is what produces the asset.
        Assert.Contains("dotnet publish 'src/GhNvda.Installer/GhNvda.Installer.csproj'", script, StringComparison.Ordinal);
        Assert.Contains("-p:RequirePayload=true", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseScriptRefusesAFileThatIsTooSmallToCarryTheRuntime()
    {
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "make-release.ps1"));

        // The 40 MB floor is the guard that caught both packaging mistakes.
        Assert.Contains("$minimumReleaseBytes = 40MB", script, StringComparison.Ordinal);
        Assert.Contains("if ($size -lt $minimumReleaseBytes)", script, StringComparison.Ordinal);
        Assert.Contains("throw", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseAssetIsNamedFromTheOneVersion()
    {
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "make-release.ps1"));
        var props = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Directory.Build.props"));

        // The script reads the version out of Directory.Build.props; it does not carry one of its own.
        Assert.Contains("<Version>([^<]+)</Version>", script, StringComparison.Ordinal);
        Assert.Contains("GhNvda-Setup-$version-win-x64.exe", script, StringComparison.Ordinal);

        var version = System.Text.RegularExpressions.Regex.Match(props, "<Version>([^<]+)</Version>").Groups[1].Value;
        Assert.DoesNotContain("\"" + version + "\"", script, StringComparison.Ordinal);
    }
}
