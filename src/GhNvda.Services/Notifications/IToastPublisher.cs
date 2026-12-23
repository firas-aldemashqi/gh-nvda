using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>
/// Raises one Windows notification. Implemented in the app project, because showing one needs the Windows
/// API and this layer stays testable on any machine.
/// <para>
/// The contract the implementation has to keep: <see cref="IsAvailable"/> is true only when this machine
/// has the app identity the installer registered, and <see cref="Publish"/> never throws and never shows
/// a dialog. A toast that cannot be shown is a toast that was not shown; the in-app list is the record
/// either way.
/// </para>
/// </summary>
public interface IToastPublisher
{
    /// <summary>True when this machine can show a notification under the app's registered identity.</summary>
    bool IsAvailable { get; }

    /// <summary>Shows one notification. Returns true when Windows accepted it.</summary>
    bool Publish(NotificationSummary notification);
}
