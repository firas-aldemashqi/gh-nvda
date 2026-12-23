using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>Where opening a notification leads.</summary>
public enum NotificationTargetKind
{
    /// <summary>The thing it is about has a screen in this app: an issue.</summary>
    Issue,

    /// <summary>The thing it is about lives on GitHub, and opens in the browser.</summary>
    Web,

    /// <summary>There is nothing to open: no repository and no address.</summary>
    None,
}

/// <summary>
/// What "open" means for one notification. <see cref="Owner"/>, <see cref="Name"/> and
/// <see cref="Number"/> are filled only for an issue, because that is the one subject this app can show
/// itself; everything else opens on github.com.
/// </summary>
public sealed record NotificationTarget(
    NotificationTargetKind Kind,
    string Url,
    string Owner,
    string Name,
    int Number)
{
    /// <summary>Nothing to open.</summary>
    public static NotificationTarget None { get; } = new(NotificationTargetKind.None, string.Empty, string.Empty, string.Empty, 0);
}

/// <summary>
/// Turns a notification into the place it refers to.
///
/// GitHub sends <c>subject.url</c> as the API address of the subject, for example
/// <c>https://api.github.com/repos/octocat/Hello-World/issues/123</c> (the shape on its notifications
/// page). The web address is built from the repository's own web address, which GitHub documents as
/// <c>https://github.com/{owner}/{name}</c>, plus the path the API address already carries, and only for
/// the two shapes whose web path is documented and differs from the API one:
///   an issue        https://github.com/octocat/Hello-World/issues/1347
///   a pull request  https://github.com/octocat/Hello-World/pull/1347
///   a commit        https://github.com/octocat/Hello-World/commit/{sha}
/// A release is identified by a numeric id in the API address and its tag is not in the payload, so the
/// repository's releases page is opened instead of a guessed tag. Anything unrecognised opens the
/// repository itself. Nothing here invents an address shape that GitHub does not document.
/// https://docs.github.com/en/rest/issues/issues#get-an-issue
/// https://docs.github.com/en/rest/pulls/pulls#get-a-pull-request
/// https://docs.github.com/en/rest/commits/commits#get-a-commit
/// </summary>
public static class NotificationTargets
{
    /// <summary>The web root GitHub documents for a repository's html_url.</summary>
    public const string WebRoot = "https://github.com/";

    private const string ApiRepositoriesMarker = "/repos/";

    /// <summary>Resolves where one notification opens.</summary>
    public static NotificationTarget Resolve(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var fullName = notification.RepositoryFullName;

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return NotificationTarget.None;
        }

        var separator = fullName.IndexOf('/');

        if (separator <= 0 || separator == fullName.Length - 1)
        {
            return NotificationTarget.None;
        }

        var owner = fullName[..separator];
        var name = fullName[(separator + 1)..];
        var repositoryPage = WebRoot + owner + "/" + name;
        var tail = SubjectTail(notification.SubjectUrl, fullName);

        if (tail is null)
        {
            return new NotificationTarget(NotificationTargetKind.Web, repositoryPage, string.Empty, string.Empty, 0);
        }

        var parts = tail.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length >= 2 && string.Equals(parts[0], "issues", StringComparison.OrdinalIgnoreCase)
            && TryNumber(parts[1], out var issueNumber))
        {
            return new NotificationTarget(NotificationTargetKind.Issue, repositoryPage + "/issues/" + NumberText.Format(issueNumber), owner, name, issueNumber);
        }

        if (parts.Length >= 2 && string.Equals(parts[0], "pulls", StringComparison.OrdinalIgnoreCase)
            && TryNumber(parts[1], out var pullNumber))
        {
            return new NotificationTarget(NotificationTargetKind.Web, repositoryPage + "/pull/" + NumberText.Format(pullNumber), string.Empty, string.Empty, 0);
        }

        if (parts.Length >= 2 && string.Equals(parts[0], "commits", StringComparison.OrdinalIgnoreCase))
        {
            return new NotificationTarget(NotificationTargetKind.Web, repositoryPage + "/commit/" + Uri.EscapeDataString(parts[1]), string.Empty, string.Empty, 0);
        }

        if (parts.Length >= 1 && string.Equals(parts[0], "releases", StringComparison.OrdinalIgnoreCase))
        {
            return new NotificationTarget(NotificationTargetKind.Web, repositoryPage + "/releases", string.Empty, string.Empty, 0);
        }

        return new NotificationTarget(NotificationTargetKind.Web, repositoryPage, string.Empty, string.Empty, 0);
    }

    /// <summary>
    /// The part of <c>subject.url</c> that follows <c>/repos/{owner}/{name}/</c>, or null when the address
    /// does not belong to that repository.
    /// </summary>
    private static string? SubjectTail(string? subjectUrl, string fullName)
    {
        if (string.IsNullOrWhiteSpace(subjectUrl))
        {
            return null;
        }

        var marker = ApiRepositoriesMarker + fullName + "/";
        var index = subjectUrl!.IndexOf(marker, StringComparison.OrdinalIgnoreCase);

        if (index < 0)
        {
            return null;
        }

        var tail = subjectUrl[(index + marker.Length)..].Trim('/');

        return tail.Length == 0 ? null : tail;
    }

    private static bool TryNumber(string value, out int number) =>
        int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out number)
        && number > 0;
}
