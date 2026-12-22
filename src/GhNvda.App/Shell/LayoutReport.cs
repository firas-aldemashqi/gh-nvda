using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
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
/// </summary>
public static class LayoutReport
{
    /// <summary>The regions the capture step checks, in reading order.</summary>
    private static readonly string[] RegionNames =
    {
        "TopBarRegion",
        "SidebarRegion",
        "ListRegion",
        "DetailRegion",
        "StatusBarRegion",
    };

    /// <summary>Writes the report for one window. Never throws: a report that cannot be written is logged by the caller.</summary>
    public static void Write(Window window, string path)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var root = window.Content as FrameworkElement;
        var regions = new List<RegionEntry>();

        foreach (var name in RegionNames)
        {
            if (Find(root, name) is { } element && element.IsVisible)
            {
                var bounds = Bounds(element, window);
                regions.Add(new RegionEntry(name, element.FlowDirection.ToString(), bounds.Left, bounds.Top, bounds.Width, bounds.Height));
            }
        }

        var report = new WindowEntry(
            window.FlowDirection.ToString(),
            window.Language?.IetfLanguageTag ?? string.Empty,
            CultureInfo.CurrentUICulture.Name,
            window.ActualWidth,
            window.ActualHeight,
            regions);

        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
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

    /// <summary>The window's direction, language and culture.</summary>
    public sealed record WindowEntry(
        string FlowDirection,
        string Language,
        string Culture,
        double Width,
        double Height,
        IReadOnlyList<RegionEntry> Regions);

    /// <summary>One region: its direction and where it sits inside the window.</summary>
    public sealed record RegionEntry(string Name, string FlowDirection, double Left, double Top, double Width, double Height);
}
