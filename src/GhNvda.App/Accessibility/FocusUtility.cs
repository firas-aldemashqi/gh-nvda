using System.Windows;
using System.Windows.Media;

namespace GhNvda.App.Accessibility;

/// <summary>
/// Moves focus to the first thing a user can actually land on inside a region.
/// Regions hold screens, so the shell cannot know which control inside a screen takes focus; it asks here.
/// </summary>
public static class FocusUtility
{
    /// <summary>
    /// Focuses the element itself when it is focusable, otherwise the first focusable descendant in
    /// visual order. Returns false when the subtree has nothing focusable, which is a defect in the screen.
    /// </summary>
    public static bool FocusFirst(UIElement? root)
    {
        if (root is null || !root.IsVisible)
        {
            return false;
        }

        if (IsFocusable(root) && root.Focus())
        {
            return true;
        }

        return FocusDescendant(root);
    }

    private static bool FocusDescendant(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);

        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is not UIElement element)
            {
                continue;
            }

            if (IsFocusable(element) && element.Focus())
            {
                return true;
            }

            if (FocusDescendant(element))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFocusable(UIElement element) =>
        element.IsVisible && element.IsEnabled && element.Focusable;
}
