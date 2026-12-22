namespace GhNvda.Contracts.Models;

/// <summary>
/// One row of the unified notification list.
/// </summary>
public sealed record NotificationSummary(
    string Id,
    string Reason,
    string SubjectTitle,
    string RepositoryFullName,
    DateTimeOffset UpdatedAt,
    bool IsUnread);
