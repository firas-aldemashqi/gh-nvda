namespace GhNvda.Contracts.Navigation;

/// <summary>
/// Where the app is, and how it got there. The shell hosts whatever this service reports.
/// Back and forward keep the whole entry, including the focused element id, so focus returns to the
/// same row and not to the top of the screen.
/// </summary>
public interface INavigationService
{
    /// <summary>The current place, or null before the first navigation.</summary>
    NavigationEntry? Current { get; }

    /// <summary>True when there is somewhere to go back to.</summary>
    bool CanGoBack { get; }

    /// <summary>True when there is somewhere to go forward to.</summary>
    bool CanGoForward { get; }

    /// <summary>Raised after the current entry changes, with the new entry.</summary>
    event EventHandler<NavigationEntry?>? CurrentChanged;

    /// <summary>Navigates to an entry and clears the forward stack.</summary>
    Task NavigateAsync(NavigationEntry entry, CancellationToken ct);

    /// <summary>Goes back one entry, if there is one.</summary>
    Task GoBackAsync(CancellationToken ct);

    /// <summary>Goes forward one entry, if there is one.</summary>
    Task GoForwardAsync(CancellationToken ct);
}
