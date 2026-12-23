namespace GhNvda.Contracts.Auth;

/// <summary>
/// The OAuth scopes the app requests. WP1 owns this list; it is here so the sign-in screen and the
/// service cannot disagree about what is being asked for.
///
/// The user fixed the scope of this phase: personal account only. Organisation-level scopes
/// (admin:org, write:org, admin:org_hook) are deliberately absent until organisations are in scope,
/// because they widen the permission page without giving this phase anything.
/// </summary>
public static class AuthScopes
{
    /// <summary>The scopes requested for the personal-account phase.</summary>
    public static IReadOnlyList<string> PersonalAccount { get; } = new[]
    {
        "repo",
        "workflow",
        "read:org",
        "notifications",
        "gist",
        "user",

        // user:follow is what GitHub requires to follow and unfollow a user account: without it the
        // two follow endpoints answer 403. https://docs.github.com/en/rest/users/followers#follow-a-user
        // Adding a scope widens the permission page a sign-in shows, so an account signed in before
        // this change has to sign in once more before the follow row can work.
        "user:follow",
        "write:discussion",
        "read:project",
        "read:packages",
        "security_events",

        // offline_access is not a permission: it asks GitHub to return an expiring access token
        // together with a refresh token, so the app renews the session instead of forcing a new
        // sign-in. GitHub requires it for an app whose tokens expire, and newly registered OAuth apps
        // only get expiring tokens from 5 January 2027 on:
        // https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#expiring-access-tokens
        "offline_access",
    };
}
