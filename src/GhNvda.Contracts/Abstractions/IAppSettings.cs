namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// Per-user settings, stored in the user's AppData folder (never next to the executable, never
/// under Program Files). Owned by WP0; WP8 keeps the location stable across updates.
///
/// Every member here is a setting the app actually reads: a value nothing consumes is not added, because
/// a switch that changes nothing is worse than a missing switch. The settings screen shows one row per
/// member, so the list of members is the list of rows.
///
/// A setter writes the file at once. It leaves the value unchanged when the file cannot be written and
/// reports that through <see cref="LastSaveFailed"/>, so the screen can say so instead of the failure
/// disappearing into a swallowed exception.
/// </summary>
public interface IAppSettings
{
    /// <summary>The account signed in last time, so the app can offer to reuse it. Null on first run.</summary>
    string? LastAccountLogin { get; }

    /// <summary>
    /// The section the app opens on, as the screen id the shell navigates to. Null means the repository
    /// list, and so does an id the shell does not know.
    /// </summary>
    string? StartSection { get; }

    /// <summary>
    /// True when the app shows a Windows notification for a new event. True on first run.
    /// Read by the notifications pass; the settings screen records the choice and nothing else.
    /// </summary>
    bool WindowsNotifications { get; }

    /// <summary>
    /// True when a download's progress is spoken at its milestones: 25, 50, 75 and 100 per cent.
    /// True on first run. Off silences the milestones only, so the start, the finish and the failure are
    /// still announced.
    /// </summary>
    bool AnnounceProgress { get; }

    /// <summary>
    /// How many days of log files the app keeps. Seven on first run, clamped to the range the log store
    /// accepts. The log store reads it when it starts, so a change takes effect on the next run.
    /// </summary>
    int LogRetentionDays { get; }

    /// <summary>
    /// True when the most recent <see cref="SaveAsync"/> could not write the file. Set by every save, so
    /// it always describes the last attempt and never an older one.
    /// </summary>
    bool LastSaveFailed { get; }

    /// <summary>Reads the file, creating defaults when it is missing or unreadable.</summary>
    Task LoadAsync(CancellationToken ct);

    /// <summary>Writes the file. A failure is recorded in <see cref="LastSaveFailed"/> and never thrown at the user.</summary>
    Task SaveAsync(CancellationToken ct);

    /// <summary>Records the account that just signed in and writes the file.</summary>
    Task SetLastAccountAsync(string? login, CancellationToken ct);

    /// <summary>Records the section the app opens on and writes the file. Null restores the default.</summary>
    Task SetStartSectionAsync(string? screenId, CancellationToken ct);

    /// <summary>Records whether the app shows Windows notifications and writes the file.</summary>
    Task SetWindowsNotificationsAsync(bool enabled, CancellationToken ct);

    /// <summary>Records whether download progress is spoken at its milestones and writes the file.</summary>
    Task SetAnnounceProgressAsync(bool enabled, CancellationToken ct);

    /// <summary>Records how many days of log files are kept and writes the file.</summary>
    Task SetLogRetentionDaysAsync(int days, CancellationToken ct);
}
