using GhNvda.Services.Api;

namespace GhNvda.Services.Auth;

/// <summary>
/// The OAuth app this build signs in as. A device-flow sign-in needs one value from GitHub: the client
/// id of a registered OAuth app with the device flow enabled. The client secret is not used at all,
/// because the device flow does not need it and a desktop app must never ship one.
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#device-flow
///
/// The client id is public by design: it identifies the app, and the device flow needs no client secret,
/// so shipping it in the build is safe and it is what makes a first run work with nothing to configure.
/// <see cref="DefaultClientId"/> is the GhNvda app registered on the owner's account. A build for a
/// different app overrides it with <see cref="ClientIdVariable"/>; an empty override falls back to the
/// default rather than to a sign-in that cannot start.
/// </summary>
public sealed class GitHubOAuthOptions
{
    /// <summary>The environment variable that overrides the built-in client id.</summary>
    public const string ClientIdVariable = "GHNVDA_OAUTH_CLIENT_ID";

    /// <summary>
    /// The client id this build signs in as: the GhNvda OAuth app, with the device flow enabled. It is a
    /// public identifier, not a secret, and it is here so a first run needs no environment at all.
    /// </summary>
    public const string DefaultClientId = "Ov23lich73Y2clEB65Tj";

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

    /// <summary>
    /// Reads the client id: the environment variable when it holds a value, otherwise the built-in one.
    /// </summary>
    public static GitHubOAuthOptions FromEnvironment() =>
        new(Resolve(Environment.GetEnvironmentVariable(ClientIdVariable)));

    /// <summary>
    /// The client id a build should use: a configured value when there is one, the built-in default
    /// otherwise. Kept separate from the environment so the rule is testable without touching the process.
    /// </summary>
    public static string Resolve(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? DefaultClientId : configured.Trim();
}
