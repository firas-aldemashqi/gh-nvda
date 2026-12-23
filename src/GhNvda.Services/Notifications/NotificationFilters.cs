namespace GhNvda.Services.Notifications;

/// <summary>
/// The three filters GitHub's notification inbox offers and its REST list does not: a mention, an
/// assignment and a review request. Each one is a <c>reason</c> value on the thread, so the list narrows
/// the pages it receives with the same table the screen names them with.
///
/// The other filters are answered by GitHub itself and match every row: the request carries
/// <c>all</c>, <c>participating</c> or <c>is_done</c> instead of a reason.
/// https://docs.github.com/en/rest/activity/notifications#about-notification-reasons
/// </summary>
public static class NotificationFilters
{
    /// <summary>The reason values GitHub reports for each filter that is narrowed here.</summary>
    public static IReadOnlyList<string> ReasonsFor(NotificationFilter filter) => filter switch
    {
        NotificationFilter.Mentions => new[] { "mention", "team_mention" },
        NotificationFilter.Assigned => new[] { "assign" },
        NotificationFilter.ReviewRequested => new[] { "review_requested" },
        _ => Array.Empty<string>(),
    };

    /// <summary>
    /// True when a row belongs to this filter. A filter GitHub answers itself matches everything, because
    /// the request already asked for it; the three reason filters match only their own reasons.
    /// </summary>
    public static bool Matches(NotificationFilter filter, string? reason)
    {
        var reasons = ReasonsFor(filter);

        if (reasons.Count == 0)
        {
            return true;
        }

        if (string.IsNullOrEmpty(reason))
        {
            return false;
        }

        foreach (var candidate in reasons)
        {
            if (string.Equals(candidate, reason, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the filter is narrowed by reason on this side rather than by the request.</summary>
    public static bool IsNarrowedHere(NotificationFilter filter) => ReasonsFor(filter).Count > 0;
}
