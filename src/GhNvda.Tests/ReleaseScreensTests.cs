using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Services;
using GhNvda.Services.Shell;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The release screens cannot be opened on this machine: WPF needs a Windows desktop. What can be held
/// here is the wiring and the contract around them, read from the sources the app ships: the section that
/// opens them, the factory that builds them, the sentences they show coming from one builder, the names
/// they announce coming from the catalog, and the three log operations having Arabic names.
/// </summary>
public class ReleaseScreensTests
{
    [Fact]
    public void TheSidebarsReleasesSectionOpensTheRealScreen()
    {
        // The sidebar is built from the section table; the releases section must still be the real screen
        // there, not the stand-in.
        Assert.True(ShellSections.Knows("releases.list"), "the sidebar no longer lists the releases section");
        Assert.Equal("releases.list", ShellSections.Start(null, "releases.list").ScreenId);
    }

    [Fact]
    public void TheFactoryBuildsBothReleaseScreens()
    {
        var factory = Source("AppSourceFull", "Shell", "ScreenFactory.cs");

        Assert.Contains("case ScreenIds.ReleasesList:", factory, StringComparison.Ordinal);
        Assert.Contains("new ReleaseListView(", factory, StringComparison.Ordinal);
        Assert.Contains("case ScreenIds.ReleaseDetail:", factory, StringComparison.Ordinal);
        Assert.Contains("new ReleaseDetailView(", factory, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseSectionBelongsToTheRepositoryLastOpened()
    {
        var shell = Source("AppSourceFull", "Shell", "ShellView.xaml.cs");

        // Without this, the releases screen opens with no repository and says so, however many
        // repositories the account has. The section is handed its own parameter type: the factory reads
        // the parameter to decide which screen to build, so the issue parameter would build nothing.
        Assert.Contains("new ReleaseListParameter(repository.Owner, repository.Name)", shell, StringComparison.Ordinal);
        Assert.Contains("case ReleaseListParameter releases:", shell, StringComparison.Ordinal);
        Assert.Contains("case ReleaseDetailParameter release:", shell, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStatusBarNamesTheReleaseThatIsOpen()
    {
        var shell = Source("AppSourceFull", "Shell", "ShellView.xaml.cs");

        Assert.Contains("Ar.Status.Release", shell, StringComparison.Ordinal);
    }

    [Fact]
    public void NeitherReleaseScreenDrawsTextByHand()
    {
        var offenders = new List<string>();

        foreach (var file in new[] { "ReleaseListView.xaml", "ReleaseDetailView.xaml" })
        {
            var xaml = Source("AppXaml", "Screens", "Releases", file);

            foreach (var line in xaml.Split('\n'))
            {
                var trimmed = line.Trim();

                if (trimmed.StartsWith("<!--", StringComparison.Ordinal))
                {
                    continue;
                }

                if (trimmed.Contains("Text=\"", StringComparison.Ordinal) && !trimmed.Contains("TextWrapping", StringComparison.Ordinal))
                {
                    offenders.Add(file + ": " + trimmed);
                }

                if (trimmed.Contains("Content=\"", StringComparison.Ordinal))
                {
                    offenders.Add(file + ": " + trimmed);
                }
            }
        }

        Assert.True(offenders.Count == 0, "text drawn by hand: " + string.Join(" | ", offenders));
    }

    [Fact]
    public void EveryNameTheReleaseScreensAnnounceIsTheCatalogText()
    {
        foreach (var file in new[] { "ReleaseListView.xaml.cs", "ReleaseDetailView.xaml.cs" })
        {
            var source = Source("AppSourceFull", "Screens", "Releases", file);

            Assert.Contains("AccessibleName => Ar.", source, StringComparison.Ordinal);
            Assert.Contains("AutomationProperties.SetName(", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheRowSentencesComeFromTheOneBuilderAndNotFromTheScreen()
    {
        var list = Source("AppSourceFull", "Screens", "Releases", "ReleaseListView.xaml.cs");
        var detail = Source("AppSourceFull", "Screens", "Releases", "ReleaseDetailView.xaml.cs");

        Assert.Contains("ReleaseText.DescribeRow(", list, StringComparison.Ordinal);
        Assert.Contains("ReleaseText.DescribeTagRow(", list, StringComparison.Ordinal);
        Assert.Contains("ReleaseText.DescribeAsset(", detail, StringComparison.Ordinal);
        Assert.Contains("ReleaseText.DetailLines(", detail, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryDownloadGoesThroughTheRunnerSoAFailureReachesTheLog()
    {
        var detail = Source("AppSourceFull", "Screens", "Releases", "ReleaseDetailView.xaml.cs");

        Assert.Contains("_context.Runner", detail, StringComparison.Ordinal);
        Assert.Contains("ReleaseOperations.Download", detail, StringComparison.Ordinal);
        Assert.Contains("ErrorText.Body(failure.Error)", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("failure.Error.Detail", detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheThreeReleaseOperationsHaveArabicNames()
    {
        foreach (var operation in new[] { LogOperations.ReleaseList, LogOperations.ReleaseDetail, LogOperations.ReleaseDownload })
        {
            var name = LogOperationNames.NameOf(operation);

            Assert.False(string.IsNullOrWhiteSpace(name), operation + " has no Arabic name");
            Assert.NotEqual(operation, name);
        }
    }

    [Fact]
    public void DownloadsLandInTheUsersOwnDownloadsFolder()
    {
        var directory = AppPaths.DownloadDirectory.Replace('\\', '/');

        Assert.Contains("/Downloads/GhNvda", directory, StringComparison.Ordinal);
        Assert.DoesNotContain("LOCALAPPDATA", directory, StringComparison.OrdinalIgnoreCase);
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Path.Combine(parts)));
}
