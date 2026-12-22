using GhNvda.Services.Navigation;
using GhNvda.Contracts.Navigation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// Back and forward keep the whole entry, including the focused element id, so returning to a place also
/// returns focus to the row the user was on. These tests hold that behaviour still.
/// </summary>
public class NavigationTests
{
    private static NavigationEntry Entry(string screenId, string focusId) =>
        new(screenId, ShellRegionId.List, "title", null, focusId);

    [Fact]
    public async Task NavigatingForwardClearsTheForwardStack()
    {
        var navigation = new NavigationService();

        await navigation.NavigateAsync(Entry("a", "row-1"), CancellationToken.None);
        await navigation.NavigateAsync(Entry("b", "row-2"), CancellationToken.None);
        await navigation.GoBackAsync(CancellationToken.None);

        Assert.True(navigation.CanGoForward);

        await navigation.NavigateAsync(Entry("c", "row-3"), CancellationToken.None);

        Assert.False(navigation.CanGoForward);
        Assert.Equal("c", navigation.Current?.ScreenId);
    }

    [Fact]
    public async Task GoingBackRestoresTheFocusedElementId()
    {
        var navigation = new NavigationService();

        await navigation.NavigateAsync(Entry("issues.list", "issue-412"), CancellationToken.None);
        await navigation.NavigateAsync(Entry("issues.detail", "comment-7"), CancellationToken.None);
        await navigation.GoBackAsync(CancellationToken.None);

        Assert.Equal("issues.list", navigation.Current?.ScreenId);
        Assert.Equal("issue-412", navigation.Current?.FocusElementId);
    }

    [Fact]
    public async Task GoingBackAtTheStartDoesNothing()
    {
        var navigation = new NavigationService();

        await navigation.GoBackAsync(CancellationToken.None);

        Assert.Null(navigation.Current);
        Assert.False(navigation.CanGoBack);
    }

    [Fact]
    public async Task TheCurrentChangedEventFiresOncePerNavigation()
    {
        var navigation = new NavigationService();
        var seen = new List<string?>();

        navigation.CurrentChanged += (_, entry) => seen.Add(entry?.ScreenId);

        await navigation.NavigateAsync(Entry("a", "x"), CancellationToken.None);
        await navigation.NavigateAsync(Entry("b", "y"), CancellationToken.None);

        Assert.Equal(new[] { "a", "b" }, seen);
    }

    [Fact]
    public void TheFiveRegionsAreInF6OrderAndWrapAround()
    {
        Assert.Equal(5, ShellRegions.All.Count);
        Assert.Equal(ShellRegionId.Sidebar, ShellRegions.Next(ShellRegionId.TopBar, backwards: false));
        Assert.Equal(ShellRegionId.TopBar, ShellRegions.Next(ShellRegionId.StatusBar, backwards: false));
        Assert.Equal(ShellRegionId.StatusBar, ShellRegions.Next(ShellRegionId.TopBar, backwards: true));
    }
}
