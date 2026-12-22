using System.Windows;
using System.Windows.Input;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Navigation;

namespace GhNvda.App.Shell;

/// <summary>
/// A screen the shell can host in a region. A screen knows nothing about the shell: it is handed to a
/// region, loaded, and its announcements are forwarded to the announcer.
/// This interface lives in the app project, not in the contracts, because it carries a WPF element:
/// the contracts stay plain .NET so they compile and test on any machine.
/// </summary>
public interface IScreen
{
    /// <summary>Stable id, e.g. "issues.list". Used by navigation, logs and the accessibility notes.</summary>
    string ScreenId { get; }

    /// <summary>The Arabic name of the screen as the reader should hear it.</summary>
    string AccessibleName { get; }

    /// <summary>The element the shell places in the region. A screen returns itself.</summary>
    UIElement View { get; }

    /// <summary>Loads the screen's data. Called after the view is in the tree, so focus and announcements work.</summary>
    Task LoadAsync(CancellationToken ct);

    /// <summary>Screen-level shortcuts with the Arabic description of each. A shortcut with no description is a defect.</summary>
    IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; }

    /// <summary>Raised when the screen wants something spoken without moving focus.</summary>
    event EventHandler<AnnouncementRequest>? AnnouncementRequested;
}

/// <summary>A request from a screen to speak one Arabic sentence.</summary>
public sealed record AnnouncementRequest(string ArabicText, AnnouncementPriority Priority);

/// <summary>
/// Builds a screen for an entry. The shell owns the factory; screens never construct each other.
/// </summary>
public interface IScreenFactory
{
    /// <summary>Creates the screen for an entry. The returned screen is not loaded yet.</summary>
    IScreen Create(NavigationEntry entry);
}
