using System.Text;

namespace GhNvda.Contracts.Localization;

/// <summary>
/// The permissions the sign-in screen shows, one line each, in the words a reader hears.
///
/// Why this exists: the screen printed the heading «يطلب التطبيق الصلاحيات التالية على حسابك:» and
/// nothing under it, so the one screen where the user consents said nothing about what is being asked
/// for. The list of scopes is <see cref="Auth.AuthScopes.PersonalAccount"/>; this type is the only place
/// that turns a scope name into an Arabic sentence, so the screen cannot show a scope nobody described
/// and a new scope cannot appear without a sentence.
///
/// A scope this type does not know is shown by its own name rather than dropped: an unknown permission
/// on the consent screen is worse than an English word beside the Arabic ones, and it is visible.
/// </summary>
public static class ScopeText
{
    /// <summary>The Arabic sentence for one scope, or the scope's own name when it is not described here.</summary>
    public static string Describe(string scope)
    {
        if (string.IsNullOrWhiteSpace(scope))
        {
            return string.Empty;
        }

        return scope switch
        {
            "repo" => Ar.Auth.Scope.Repo,
            "workflow" => Ar.Auth.Scope.Workflow,
            "read:org" => Ar.Auth.Scope.ReadOrg,
            "notifications" => Ar.Auth.Scope.Notifications,
            "gist" => Ar.Auth.Scope.Gist,
            "user" => Ar.Auth.Scope.User,
            "user:follow" => Ar.Auth.Scope.UserFollow,
            "write:discussion" => Ar.Auth.Scope.WriteDiscussion,
            "read:project" => Ar.Auth.Scope.ReadProject,
            "read:packages" => Ar.Auth.Scope.ReadPackages,
            "security_events" => Ar.Auth.Scope.SecurityEvents,
            "offline_access" => Ar.Auth.Scope.OfflineAccess,
            _ => scope,
        };
    }

    /// <summary>
    /// One line per scope, in the order the app requests them, with a repeated scope kept once: the same
    /// permission listed twice reads as two permissions.
    /// </summary>
    public static IReadOnlyList<string> DescribeAll(IEnumerable<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);

        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var scope in scopes)
        {
            if (string.IsNullOrWhiteSpace(scope) || !seen.Add(scope))
            {
                continue;
            }

            lines.Add(Describe(scope));
        }

        return lines;
    }

    /// <summary>
    /// The whole block the sign-in screen shows: the heading, then one permission per line. This is what
    /// a reader hears with one read command, so it is built in one place instead of at the screen.
    /// </summary>
    public static string Section(IEnumerable<string> scopes)
    {
        var lines = DescribeAll(scopes);

        if (lines.Count == 0)
        {
            return Ar.Device.Scope.Body;
        }

        var text = new StringBuilder();
        text.Append(Ar.Device.Scope.Body);

        foreach (var line in lines)
        {
            text.Append(Environment.NewLine);
            text.Append(line);
        }

        return text.ToString();
    }
}
