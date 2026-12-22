using System.Windows;

namespace GhNvda.App.Shell;

/// <summary>
/// A screen that can say which regions it puts on the window, so the layout report can describe what a
/// person is actually looking at. The shell reports its five regions; the sign-in screen reports its form
/// and its status pane. A screen that does not implement this still appears in the report, through the
/// fallback that walks the visual tree for the shell's region names.
/// </summary>
public interface ILayoutRegions
{
    /// <summary>The regions this screen shows, in reading order, with the names the report uses.</summary>
    IReadOnlyList<LayoutRegion> LayoutRegions { get; }
}

/// <summary>One region of a screen: the name the report prints, and the element it measures.</summary>
/// <param name="Name">The name the layout report and the capture step use.</param>
/// <param name="Element">The element whose direction and rectangle are reported.</param>
public sealed record LayoutRegion(string Name, FrameworkElement Element);
