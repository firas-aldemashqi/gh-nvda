namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// Per-user settings, stored in the user's AppData folder (never next to the executable, never
/// under Program Files). Owned by WP0; WP8 keeps the location stable across updates.
/// </summary>
public interface IAppSettings
{
    /// <summary>The account signed in last time, so the app can offer to reuse it. Null on first run.</summary>
    string? LastAccountLogin { get; }

    /// <summary>The section the app opens on. Null means the repository list.</summary>
    string? StartSection { get; }

    /// <summary>Reads the file, creating defaults when it is missing or unreadable.</summary>
    Task LoadAsync(CancellationToken ct);

    /// <summary>Writes the file. Failures are logged by the caller and never thrown at the user.</summary>
    Task SaveAsync(CancellationToken ct);

    /// <summary>Records the account that just signed in and writes the file.</summary>
    Task SetLastAccountAsync(string? login, CancellationToken ct);
}
