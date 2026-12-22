namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// Speaks a result without moving focus. Backed by a UI Automation notification on the focused
/// element, with a polite live-region fallback for readers that ignore notifications.
/// One announcement per operation: never one per row.
/// </summary>
public interface IAnnouncer
{
    /// <summary>Announces a finished result. The text must be Arabic, complete, and in the past tense.</summary>
    void Announce(string arabicText, AnnouncementPriority priority = AnnouncementPriority.Polite);

    /// <summary>Announces a failure assertively. The caller still shows the error dialog.</summary>
    void AnnounceError(string arabicText);
}

/// <summary>How urgently a reader should say the text.</summary>
public enum AnnouncementPriority
{
    /// <summary>Queued behind whatever is being read. The normal choice.</summary>
    Polite,

    /// <summary>Interrupts. For failures and for the one result the user is waiting for.</summary>
    Assertive,
}
