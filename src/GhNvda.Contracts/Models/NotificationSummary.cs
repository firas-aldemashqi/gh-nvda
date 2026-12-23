namespace GhNvda.Contracts.Models;

/// <summary>
/// One row of the unified notification list.
/// <para>
/// <see cref="SubjectType"/> and <see cref="SubjectUrl"/> are what the row is about and where it lives:
/// GitHub sends the type verbatim and never documents a closed set of values, so the value is carried
/// as it arrived and the Arabic name for it is chosen by the screen, never guessed here.
/// </para>
/// </summary>
public sealed record NotificationSummary(
    string Id,
    string Reason,
    string SubjectTitle,
    string RepositoryFullName,
    DateTimeOffset UpdatedAt,
    bool IsUnread,
    string SubjectType = "",
    string? SubjectUrl = null);
