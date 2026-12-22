namespace GhNvda.Services.Api;

/// <summary>
/// How the API client reaches GitHub. Defaults are GitHub.com; the only reason to change them is a
/// test that points the client at a stub, which is why every member is settable.
/// </summary>
public sealed class GitHubApiOptions
{
    /// <summary>The REST root, ending in a slash so a relative path resolves under it.</summary>
    public string ApiBaseUrl { get; init; } = GitHubEndpoints.ApiBaseUrl;

    /// <summary>The value sent in X-GitHub-Api-Version.</summary>
    public string ApiVersion { get; init; } = GitHubEndpoints.ApiVersion;

    /// <summary>The value sent in User-Agent, which GitHub requires on every request.</summary>
    public string UserAgent { get; init; } = GitHubEndpoints.UserAgent;

    /// <summary>The full GraphQL address, derived from <see cref="ApiBaseUrl"/>.</summary>
    public string GraphQlUrl => new Uri(new Uri(ApiBaseUrl), GitHubEndpoints.GraphQlPath).ToString();
}
