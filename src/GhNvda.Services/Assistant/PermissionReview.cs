using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>
/// The periodic review of what the assistant has been granted: every three days, the first time the app
/// opens, it lists the permissions in force and asks whether anything should change.
///
/// The list is read from the grants themselves, never kept as a second copy, so what he is shown and
/// what the gate enforces cannot drift apart. Dismissing the review changes nothing: it only restarts
/// the three days.
/// </summary>
public static class PermissionReview
{
    /// <summary>How long a review lasts before the next one is due.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromDays(3);

    /// <summary>
    /// True when a review is due: something is granted, and the last acknowledgement is older than the
    /// period. With nothing granted there is nothing to review, so the app shows nothing at all.
    /// </summary>
    public static bool IsDue(AgentPermissions permissions, DateTimeOffset? acknowledgedAt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        if (permissions.GrantedCount == 0)
        {
            return false;
        }

        return acknowledgedAt is null || now - acknowledgedAt.Value >= Period;
    }

    /// <summary>
    /// One line per granted permission, most powerful first, each with its own sentence. This is the
    /// dialog's body, and it is built from the grants rather than from a stored list.
    /// </summary>
    public static IReadOnlyList<string> Lines(AgentPermissions permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        return AgentPermissions.All
            .Where(permissions.Grants)
            .Select(permission => Strings.Format(
                Ar.Agent.Review.Line,
                Bidi.Isolate(AgentPermissions.NameOf(permission)),
                AgentPermissions.SentenceOf(permission)))
            .ToList();
    }

    /// <summary>The question that closes the list, in one sentence.</summary>
    public static string Question => Ar.Agent.Review.Question;
}
