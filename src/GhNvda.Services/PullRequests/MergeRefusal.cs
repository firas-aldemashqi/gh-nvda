using GhNvda.Contracts.Models;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// Why GitHub refused a merge it was asked for. A closed set, so the screen says one Arabic sentence per
/// reason and never prints GitHub's English message at the reader.
///
/// The list follows GitHub's own refusals, which arrive as a 405 with a message: a pull request that is not
/// mergeable, a required check that is expected, a missing approving review, a conversation that must be
/// resolved, a branch protection rule, a merge method the repository does not allow, a head branch that
/// changed under the request, and a pull request that was already merged.
/// https://docs.github.com/en/rest/pulls/pulls#merge-a-pull-request
/// </summary>
public enum MergeRefusal
{
    /// <summary>A branch protection rule or a repository rule refused the merge.</summary>
    Protected,

    /// <summary>The repository does not allow the merge method that was chosen.</summary>
    MethodNotAllowed,

    /// <summary>An approving review is required and is not there.</summary>
    ReviewRequired,

    /// <summary>A required status check is expected, failed or missing.</summary>
    ChecksRequired,

    /// <summary>A review conversation must be resolved first.</summary>
    ConversationNotResolved,

    /// <summary>Git can not merge the two branches as they stand.</summary>
    NotMergeable,

    /// <summary>The head branch moved after the screen read it.</summary>
    HeadChanged,

    /// <summary>The pull request was already merged.</summary>
    AlreadyMerged,

    /// <summary>A refusal this app has no sentence of its own for.</summary>
    Unknown,
}

/// <summary>
/// Turns GitHub's refusal message into one of the reasons above.
///
/// The message is English developer text and is never shown: <see cref="GitHubError.Detail"/> is matched
/// here and then dropped, and the screen says a catalog sentence instead. Anything not recognised stays
/// <see cref="MergeRefusal.Unknown"/>, which is an honest answer rather than a friendlier guess.
/// </summary>
public static class MergeRefusals
{
    /// <summary>The reason carried by one classified failure.</summary>
    public static MergeRefusal Classify(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Classify(error.Detail);
    }

    /// <summary>The reason in one message, or <see cref="MergeRefusal.Unknown"/>.</summary>
    public static MergeRefusal Classify(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return MergeRefusal.Unknown;
        }

        var text = message.Trim();

        if (Mentions(text, "already merged"))
        {
            return MergeRefusal.AlreadyMerged;
        }

        // A method the repository does not allow is refused with its own sentence, before any generic
        // "not allowed" reading, because the fix is a different merge method and not a permission.
        if (Mentions(text, "not allowed on this repository") || Mentions(text, "merge method"))
        {
            return MergeRefusal.MethodNotAllowed;
        }

        if (Mentions(text, "conversation must be resolved") || Mentions(text, "unresolved conversation"))
        {
            return MergeRefusal.ConversationNotResolved;
        }

        if (Mentions(text, "status check") || Mentions(text, "required check"))
        {
            return MergeRefusal.ChecksRequired;
        }

        if (Mentions(text, "approving review") || Mentions(text, "review is required") || Mentions(text, "reviews are required"))
        {
            return MergeRefusal.ReviewRequired;
        }

        if (Mentions(text, "head branch was modified") || Mentions(text, "base branch was modified"))
        {
            return MergeRefusal.HeadChanged;
        }

        // Protection and repository rules come next: GitHub words them several ways, and each of these
        // reads as "a rule refused this" rather than as "git cannot do it".
        if (Mentions(text, "protected branch")
            || Mentions(text, "branch protection")
            || Mentions(text, "policy prohibits")
            || Mentions(text, "repository rule")
            || Mentions(text, "ruleset")
            || Mentions(text, "must be signed")
            || Mentions(text, "signature")
            || Mentions(text, "is blocked"))
        {
            return MergeRefusal.Protected;
        }

        if (Mentions(text, "not mergeable") || Mentions(text, "cannot be merged") || Mentions(text, "not possible"))
        {
            return MergeRefusal.NotMergeable;
        }

        return MergeRefusal.Unknown;
    }

    private static bool Mentions(string text, string fragment) =>
        text.Contains(fragment, StringComparison.OrdinalIgnoreCase);
}
