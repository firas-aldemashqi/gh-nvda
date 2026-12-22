using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;

namespace GhNvda.Services.Auth;

/// <summary>
/// The token the API client sends, renewed when it is about to expire. GitHub issues expiring access
/// tokens together with a refresh token, and newly registered OAuth apps get nothing else from
/// 5 January 2027 on, so a session that cannot renew itself would stop working eight hours after
/// sign-in: https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#expiring-access-tokens
///
/// Renewal happens before the token is used, not after a 401: an expired token that reaches GitHub is
/// a failed call the user has to read about.
/// </summary>
public sealed class GitHubTokenSession : IAccessTokenProvider, IDisposable
{
    /// <summary>Renew this long before the token actually expires, so a slow request cannot race it.</summary>
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(2);

    private readonly GitHubOAuthOptions _options;
    private readonly ITokenStore _tokens;
    private readonly IAppSettings _settings;
    private readonly IAppLogger _logger;
    private readonly HttpClient _http;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private bool _disposed;

    /// <summary>Creates the session over the store the sign-in wrote to.</summary>
    public GitHubTokenSession(
        GitHubOAuthOptions options,
        ITokenStore tokens,
        IAppSettings settings,
        IAppLogger logger,
        HttpMessageHandler? handler = null,
        Func<DateTimeOffset>? utcNow = null)
    {
        _options = options;
        _tokens = tokens;
        _settings = settings;
        _logger = logger;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public async Task<string> GetTokenAsync(CancellationToken ct)
    {
        var login = _settings.LastAccountLogin;

        if (string.IsNullOrWhiteSpace(login))
        {
            throw NoSession();
        }

        var stored = await _tokens.LoadAsync(login).ConfigureAwait(false);

        if (stored is null)
        {
            throw NoSession();
        }

        if (stored.ExpiresAt is null || stored.ExpiresAt > _utcNow() + RefreshMargin)
        {
            return stored.Token;
        }

        if (string.IsNullOrEmpty(stored.RefreshToken))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Auth,
                LogOperations.ApiRestGet,
                "The access token expired and there is no refresh token. Sign in again."));
        }

        return await RefreshAsync(stored, ct).ConfigureAwait(false);
    }

    /// <summary>Releases the HTTP client used for renewal.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _http.Dispose();
        _refreshGate.Dispose();
    }

    private async Task<string> RefreshAsync(StoredToken stored, CancellationToken ct)
    {
        await _refreshGate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            // Another caller may have renewed it while this one waited for the gate.
            var current = await _tokens.LoadAsync(stored.AccountId).ConfigureAwait(false);

            if (current is not null && (current.ExpiresAt is null || current.ExpiresAt > _utcNow() + RefreshMargin))
            {
                return current.Token;
            }

            var refreshToken = current?.RefreshToken ?? stored.RefreshToken;

            if (string.IsNullOrEmpty(refreshToken))
            {
                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.Auth,
                    LogOperations.AuthDeviceFlow,
                    "The refresh token is missing. Sign in again."));
            }

            var form = new Dictionary<string, string>
            {
                // The refresh request needs no client secret when the token came from the device flow.
                ["client_id"] = _options.ClientId,
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, GitHubEndpoints.TokenUrl)
            {
                Content = new FormUrlEncodedContent(form),
            };
            GitHubHttp.ApplyOAuthHeaders(request);

            var (response, body) = await GitHubHttp.SendAsync(_http, request, LogOperations.AuthDeviceFlow, ct).ConfigureAwait(false);

            using (response)
            {
                var payload = GitHubPayloads.Parse<TokenPayload>(body);

                if (payload?.AccessToken is { Length: > 0 })
                {
                    var renewed = new StoredToken(
                        stored.AccountId,
                        current?.Login ?? stored.Login,
                        payload.AccessToken,
                        current?.Scopes ?? stored.Scopes,
                        ExpiresAt(payload.ExpiresIn),
                        payload.RefreshToken ?? refreshToken,
                        ExpiresAt(payload.RefreshTokenExpiresIn));

                    await _tokens.SaveAsync(renewed).ConfigureAwait(false);
                    _logger.Info(LogOperations.AuthDeviceFlow, LogMessages.TokenRefreshed);

                    return renewed.Token;
                }

                var error = payload?.Error ?? "refresh_failed";

                if (string.Equals(error, "bad_refresh_token", StringComparison.Ordinal))
                {
                    // GitHub says the pair is dead: do not keep a dead secret on disk.
                    await _tokens.DeleteAsync(stored.AccountId).ConfigureAwait(false);
                }

                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.Auth,
                    LogOperations.AuthDeviceFlow,
                    "The session could not be renewed (" + error + "). Sign in again."));
            }
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private DateTimeOffset? ExpiresAt(int? seconds) =>
        seconds is > 0 ? _utcNow().AddSeconds(seconds.Value) : null;

    private static GitHubException NoSession() =>
        new(GitHubError.Create(GitHubErrorKind.Auth, LogOperations.ApiRestGet, "Nobody is signed in on this machine."));
}
