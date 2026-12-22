using GhNvda.Contracts.Localization;

namespace GhNvda.Contracts.Navigation;

/// <summary>
/// The five areas of the window. F6 cycles them in this order and Shift+F6 walks back.
/// There is no sixth: a new area means a change to this contract.
/// </summary>
public enum ShellRegionId
{
    /// <summary>Search, notifications, account and the repository switcher.</summary>
    TopBar,

    /// <summary>The account tree: the sections of the current repository.</summary>
    Sidebar,

    /// <summary>The list of the current section.</summary>
    List,

    /// <summary>The detail of the selected item.</summary>
    Detail,

    /// <summary>Repository, branch, connection, rate limit and the last announcement.</summary>
    StatusBar,
}

/// <summary>One region: its id, the resource key for its Arabic name, and its F6 order.</summary>
public sealed record RegionDefinition(ShellRegionId Region, string NameKey, int TabOrder);

/// <summary>
/// The fixed region table. The shell, the F6 cycler and the accessibility tests all read this,
/// so the order and the names cannot drift apart.
/// </summary>
public static class ShellRegions
{
    /// <summary>The five regions in F6 order.</summary>
    public static IReadOnlyList<RegionDefinition> All { get; } = new[]
    {
        new RegionDefinition(ShellRegionId.TopBar, Ar.A11y.Landmark.TopBar, 0),
        new RegionDefinition(ShellRegionId.Sidebar, Ar.A11y.Landmark.Navigation, 1),
        new RegionDefinition(ShellRegionId.List, Ar.A11y.Landmark.Main, 2),
        new RegionDefinition(ShellRegionId.Detail, Ar.A11y.Landmark.Details, 3),
        new RegionDefinition(ShellRegionId.StatusBar, Ar.A11y.Landmark.Status, 4),
    };

    /// <summary>The resource key for one region's Arabic name.</summary>
    public static string NameKeyOf(ShellRegionId region)
    {
        foreach (var definition in All)
        {
            if (definition.Region == region)
            {
                return definition.NameKey;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(region), region, "Unknown shell region.");
    }

    /// <summary>The next region in F6 order, wrapping at both ends.</summary>
    public static ShellRegionId Next(ShellRegionId region, bool backwards)
    {
        var index = 0;
        for (var i = 0; i < All.Count; i++)
        {
            if (All[i].Region == region)
            {
                index = i;
                break;
            }
        }

        var count = All.Count;
        var next = backwards ? (index - 1 + count) % count : (index + 1) % count;
        return All[next].Region;
    }
}
