using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GhNvda.App.Accessibility;

/// <summary>
/// Moves focus to the first thing a user can actually land on inside a region, respecting
/// <see cref="KeyboardNavigation.TabIndexProperty"/> and focusing the selected item inside a
/// <see cref="ListBox"/> so NVDA announces the active item immediately instead of only the container.
/// </summary>
public static class FocusUtility
{
    /// <summary>
    /// Focuses the best initial focus target inside <paramref name="root"/>, preferring the lowest
    /// <c>TabIndex</c> among visible enabled tab stops. When the target is a <see cref="ListBox"/>,
    /// focuses its selected (or first) <see cref="ListBoxItem"/> container directly.
    /// </summary>
    public static bool FocusFirst(UIElement? root)
    {
        if (root is null || !root.IsVisible)
        {
            return false;
        }

        if (root is ListBox directList)
        {
            return FocusListBox(directList);
        }

        if (IsTabCandidate(root))
        {
            return root.Focus();
        }

        var candidates = new List<(UIElement Element, int TabIndex, int Order)>();
        CollectCandidates(root, candidates);

        if (candidates.Count == 0)
        {
            return FocusAnyFocusableDescendant(root);
        }

        candidates.Sort((left, right) =>
        {
            var byTab = left.TabIndex.CompareTo(right.TabIndex);
            return byTab != 0 ? byTab : left.Order.CompareTo(right.Order);
        });

        foreach (var (element, _, _) in candidates)
        {
            if (element is ListBox listBox && FocusListBox(listBox))
            {
                return true;
            }

            if (element.Focus())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Focuses the selected item of a <see cref="ListBox"/> (or the first item if none is selected).</summary>
    public static bool FocusListBox(ListBox listBox)
    {
        if (!listBox.IsVisible || !listBox.IsEnabled)
        {
            return false;
        }

        if (listBox.Items.Count > 0)
        {
            var index = listBox.SelectedIndex >= 0 && listBox.SelectedIndex < listBox.Items.Count
                ? listBox.SelectedIndex
                : 0;

            listBox.ScrollIntoView(listBox.Items[index]);
            listBox.UpdateLayout();

            if (listBox.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item && item.Focus())
            {
                return true;
            }
        }

        return listBox.Focus();
    }

    /// <summary>True when <paramref name="root"/> currently contains keyboard focus.</summary>
    public static bool ContainsFocus(UIElement? root) => root is not null && root.IsKeyboardFocusWithin;

    private static void CollectCandidates(DependencyObject node, List<(UIElement Element, int TabIndex, int Order)> candidates)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);

        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is not UIElement element || !element.IsVisible)
            {
                continue;
            }

            if (element is ListBox listBox && listBox.IsEnabled && listBox.Focusable && KeyboardNavigation.GetIsTabStop(listBox))
            {
                candidates.Add((listBox, KeyboardNavigation.GetTabIndex(listBox), candidates.Count));
                // Do not descend into ListBoxItems; FocusListBox selects the right container.
                continue;
            }

            if (IsTabCandidate(element))
            {
                candidates.Add((element, KeyboardNavigation.GetTabIndex(element), candidates.Count));
            }

            CollectCandidates(element, candidates);
        }
    }

    private static bool FocusAnyFocusableDescendant(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);

        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is not UIElement element || !element.IsVisible)
            {
                continue;
            }

            if (element.IsEnabled && element.Focusable && element.Focus())
            {
                return true;
            }

            if (FocusAnyFocusableDescendant(element))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTabCandidate(UIElement element) =>
        element.IsVisible
        && element.IsEnabled
        && element.Focusable
        && KeyboardNavigation.GetIsTabStop(element);
}
