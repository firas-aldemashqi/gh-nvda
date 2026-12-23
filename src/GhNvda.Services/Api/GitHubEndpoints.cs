namespace GhNvda.Services.Api;

/// <summary>
/// Every address and fixed header value this app sends to GitHub, in one place, each with the page it
/// was read from. Nothing here was guessed: a wrong endpoint or a wrong header value is the kind of
/// defect that only shows up against the live service, so each one is quoted from GitHub's own docs.
/// </summary>
public static class GitHubEndpoints
{
    /// <summary>
    /// The REST root. REST paths are relative to this, and the GraphQL endpoint hangs off it.
    /// https://docs.github.com/en/rest/using-the-rest-api/getting-started-with-the-rest-api
    /// </summary>
    public const string ApiBaseUrl = "https://api.github.com/";

    /// <summary>
    /// The uploads root, which is a different host from the API on purpose: a release asset is posted to
    /// uploads.github.com and nowhere else, and a file posted to the API host is a 404 that reads like a
    /// permission problem. The path after it is the release's own upload address.
    /// https://docs.github.com/en/rest/releases/assets#upload-a-release-asset
    /// </summary>
    public const string UploadsBaseUrl = "https://uploads.github.com/";

    /// <summary>
    /// The one GraphQL endpoint on GitHub.com; the operation travels in the POST body.
    /// https://docs.github.com/en/graphql/guides/forming-calls-with-graphql#the-graphql-endpoint
    /// </summary>
    public const string GraphQlPath = "graphql";

    /// <summary>
    /// The REST API version this client asks for. The versions page lists 2026-03-10 as current and
    /// says a request without the header falls back to 2022-11-28, so the app states the version it
    /// was written against instead of drifting with the default.
    /// https://docs.github.com/en/rest/about-the-rest-api/api-versions#specifying-an-api-version
    /// </summary>
    public const string ApiVersion = "2026-03-10";

    /// <summary>
    /// The User-Agent every request must carry: GitHub rejects requests without one.
    /// https://docs.github.com/en/rest/using-the-rest-api/getting-started-with-the-rest-api#user-agent
    /// </summary>
    public const string UserAgent = "GhNvda";

    /// <summary>
    /// The media type GitHub recommends for REST requests and responses.
    /// https://docs.github.com/en/rest/using-the-rest-api/getting-started-with-the-rest-api#accept
    /// </summary>
    public const string RestAccept = "application/vnd.github+json";

    /// <summary>
    /// Step 1 of the device flow: ask for a device code and a user code.
    /// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-1-app-requests-the-device-and-user-verification-codes-from-github
    /// </summary>
    public const string DeviceCodeUrl = "https://github.com/login/device/code";

    /// <summary>
    /// Step 3 of the device flow, and the same address that trades a refresh token for a new access
    /// token. The grant type in the body decides which of the two it is.
    /// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-3-app-polls-github-to-check-if-the-user-authorized-the-device
    /// </summary>
    public const string TokenUrl = "https://github.com/login/oauth/access_token";

    /// <summary>
    /// The page the user types the code on. GitHub returns this value in the device-code response, so
    /// the app shows what GitHub sent; this constant is only the fallback for a reply without it.
    /// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-2-prompt-the-user-to-enter-the-user-code-in-a-browser
    /// </summary>
    public const string VerificationUrl = "https://github.com/login/device";
}
