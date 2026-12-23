using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GhNvda.App.Shell;

/// <summary>
/// Writes what the app itself believes about its direction and where its regions landed, as a small
/// JSON file, when it is started with <c>--layout-report &lt;path&gt;</c>.
///
/// This is the only way CI can tell a right-to-left window from a left-to-right one without reading
/// Arabic off a bitmap: the screenshot shows the pixels, this file says which element is where, and
/// the capture step fails when the two disagree. It is a test hook, like <c>--demo</c>, and it is
/// inert unless the flag is passed.
///
/// Every screen reports its own regions through <see cref="ILayoutRegions"/>, so the report always
/// describes the screen that is on the window: the shell reports five, the sign-in screen reports its
/// form and its status pane.
/// </summary>
public static class LayoutReport
{
    /// <summary>The regions the shell puts on the window, used when the hosted screen cannot say.</summary>
    private static readonly string[] ShellRegionNames =
    {
        "TopBarRegion",
        "SidebarRegion",
        "ListRegion",
        "DetailRegion",
        "StatusBarRegion",
    };

    /// <summary>Writes the report for one window. Never throws on a missing region; the caller guards the file.</summary>
    public static void Write(Window window, string path)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var hosted = (window.Content as ContentControl)?.Content as FrameworkElement;
        var regions = new List<RegionEntry>();

        foreach (var region in Regions(hosted))
        {
            if (!region.Element.IsVisible)
            {
                continue;
            }

            var bounds = Bounds(region.Element, window);
            regions.Add(new RegionEntry(
                region.Name,
                region.Element.FlowDirection.ToString(),
                bounds.Left,
                bounds.Top,
                bounds.Width,
                bounds.Height));
        }

        var report = new WindowEntry(
            window.FlowDirection.ToString(),
            window.Language?.IetfLanguageTag ?? string.Empty,
            CultureInfo.CurrentUICulture.Name,
            window.ActualWidth,
            window.ActualHeight,
            hosted?.GetType().Name ?? string.Empty,
            Screen(window),
            regions);

        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    /// <summary>
    /// The screen id the shell is showing, so a capture can prove the window it photographed is the one it
    /// asked for. Thirteen screenshots of thirteen sections that were all the same window is exactly the
    /// defect this field exists to catch: the picture cannot tell, this can.
    /// </summary>
    private static string Screen(Window window) =>
        window is MainWindow main && main.RootHost.Content is ShellView shell
            ? shell.CurrentScreenId ?? string.Empty
            : string.Empty;

    /// <summary>
    /// The regions of the hosted screen: what it publishes, or, for a screen that publishes nothing, the
    /// shell's named regions found in the visual tree.
    /// </summary>
    private static IReadOnlyList<LayoutRegion> Regions(FrameworkElement? hosted)
    {
        if (hosted is ILayoutRegions publisher)
        {
            return publisher.LayoutRegions;
        }

        var found = new List<LayoutRegion>();

        foreach (var name in ShellRegionNames)
        {
            if (Find(hosted, name) is { } element)
            {
                found.Add(new LayoutRegion(name, element));
            }
        }

        return found;
    }

    /// <summary>The pixel rectangle of an element inside the window, whatever its nesting.</summary>
    private static Rect Bounds(FrameworkElement element, Window window)
    {
        try
        {
            var origin = element.TransformToAncestor(window).Transform(new Point(0, 0));
            return new Rect(origin.X, origin.Y, element.ActualWidth, element.ActualHeight);
        }
        catch (InvalidOperationException)
        {
            // Not connected to this window's visual tree (a screen built but not hosted yet).
            return Rect.Empty;
        }
    }

    private static FrameworkElement? Find(DependencyObject? node, string name)
    {
        if (node is null)
        {
            return null;
        }

        if (node is FrameworkElement element && string.Equals(element.Name, name, StringComparison.Ordinal))
        {
            return element;
        }

        var count = VisualTreeHelper.GetChildrenCount(node);

        for (var index = 0; index < count; index++)
        {
            if (Find(VisualTreeHelper.GetChild(node, index), name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The window's direction, language, culture, the hosted screen and its regions.</summary>
    public sealed record WindowEntry(
        string FlowDirection,
        string Language,
        string Culture,
        double Width,
        double Height,
        string Screen,
        string ScreenId,
        IReadOnlyList<RegionEntry> Regions);

    /// <summary>One region: its direction and where it sits inside the window.</summary>
    public sealed record RegionEntry(string Name, string FlowDirection, double Left, double Top, double Width, double Height);
}
