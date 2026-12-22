using GhNvda.Services.Api;

namespace GhNvda.Services.Auth;

/// <summary>
/// The OAuth app this build signs in as. A device-flow sign-in needs one value from GitHub: the client
/// id of a registered OAuth app with the device flow enabled. The client secret is not used at all,
/// because the device flow does not need it and a desktop app must never ship one.
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#device-flow
///
/// The id is configuration, not code: it is read from <see cref="ClientIdVariable"/> so a build never
/// carries a value nobody can check, and a missing id produces a clear failure instead of a sign-in
/// that cannot work. BUILD.md says how to register the app and set it.
/// </summary>
public sealed class GitHubOAuthOptions
{
    /// <summary>The environment variable that holds the OAuth app's client id.</summary>
    public const string ClientIdVariable = "GHNVDA_OAUTH_CLIENT_ID";

    /// <summary>Creates the options for one client id.</summary>
    public GitHubOAuthOptions(string clientId)
    {
        ClientId = clientId?.Trim() ?? string.Empty;
    }

    /// <summary>The OAuth app client id, or an empty string when none is configured.</summary>
    public string ClientId { get; }

    /// <summary>The REST root the signed-in account is read from.</summary>
    public string ApiBaseUrl { get; init; } = GitHubEndpoints.ApiBaseUrl;

    /// <summary>The value sent in X-GitHub-Api-Version.</summary>
    public string ApiVersion { get; init; } = GitHubEndpoints.ApiVersion;

    /// <summary>The value sent in User-Agent.</summary>
    public string UserAgent { get; init; } = GitHubEndpoints.UserAgent;

    /// <summary>True when a sign-in can start at all.</summary>
    public bool HasClientId => !string.IsNullOrWhiteSpace(ClientId);

    /// <summary>Reads the client id from the environment, so no build carries a hard-coded value.</summary>
    public static GitHubOAuthOptions FromEnvironment() =>
        new(Environment.GetEnvironmentVariable(ClientIdVariable) ?? string.Empty);
}
