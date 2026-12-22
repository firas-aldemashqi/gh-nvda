namespace GhNvda.Services.Api;

/// <summary>
/// Hands the API client the token to send, or renews it when it is about to expire. The client asks
/// per request, so a token refreshed in the background is picked up by the next call instead of the
/// client holding a copy that quietly goes stale.
/// </summary>
public interface IAccessTokenProvider
{
    /// <summary>
    /// The access token to send. Throws <see cref="GhNvda.Contracts.Models.GitHubException"/> with
    /// kind Auth when nobody is signed in or the session cannot be renewed.
    /// </summary>
    Task<string> GetTokenAsync(CancellationToken ct);
}
