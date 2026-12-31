using System.Globalization;
using System.Net;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;

using GhNvda.Services.Credentials;

namespace GhNvda.Services.Auth;

/// <summary>Result of attempting to restore a saved session at application startup.</summary>
public sealed record SessionRestoreResult(AccountInfo? Account, bool Expired)
{
    /// <summary>No saved session exists on this machine.</summary>
    public static SessionRestoreResult None { get; } = new(null, false);

    /// <summary>A saved session existed but its token expired and could not be renewed.</summary>
    public static SessionRestoreResult SessionExpired { get; } = new(null, true);

    /// <summary>A saved session was restored and is ready to open the shell.</summary>
    public static SessionRestoreResult Restored(AccountInfo account) => new(account, false);
}

/// <summary>
/// The real sign-in. The device flow is the primary route and a pasted token is the fallback; both end
/// with a token in <see cref="ITokenStore"/> and an <see cref="AccountInfo"/> GitHub itself confirmed.
///
/// The flow is GitHub's, step for step:
///   1 POST /login/device/code with the client id and the scopes, and show the user code it returns;
///   3 POST /login/oauth/access_token with the device code every interval seconds until it answers
///     with a token, with authorization_pending, with slow_down, or with a terminal error.
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#device-flow
///
/// Nothing here writes a token anywhere except the token store: no log line, no exception message, no
/// ToString. The one detail that reaches an error is GitHub's own message, and it passes the redactor.
/// </summary>
public sealed class GitHubAuthService : IAuthService, IDisposable
{
    /// <summary>The grant type the device flow requires, quoted from GitHub's parameter table.</summary>
    private const string DeviceGrantType = "urn:ietf:params:oauth:grant-type:device_code";

    /// <summary>GitHub's documented defaults, used when a reply omits the value.</summary>
    private const int DefaultIntervalSeconds = 5;
    private const int DefaultExpiresInSeconds = 900;

    /// <summary>How many extra polls to allow past the arithmetic, so a reply cannot trap the loop.</summary>
    private const int PollSlack = 3;

    private readonly GitHubOAuthOptions _options;
    private readonly ITokenStore _tokens;
    private readonly IAppSettings _settings;
    private readonly IAppLogger _logger;
    private readonly HttpClient _http;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<DateTimeOffset> _utcNow;
    private bool _disposed;

    /// <summary>
    /// Creates the sign-in service. <paramref name="handler"/> and <paramref name="delay"/> are what let
    /// the whole flow be tested without a network and without waiting.
    /// </summary>
    public GitHubAuthService(
        GitHubOAuthOptions options,
        ITokenStore tokens,
        IAppSettings settings,
        IAppLogger logger,
        HttpMessageHandler? handler = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<DateTimeOffset>? utcNow = null)
    {
        _options = options;
        _tokens = tokens;
        _settings = settings;
        _logger = logger;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _delay = delay ?? ((wait, token) => Task.Delay(wait, token));
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public async Task<AuthResult> SignInWithDeviceFlowAsync(
        IReadOnlyList<string> scopes,
        IProgress<DeviceFlowState> progress,
        CancellationToken ct)
    {
        progress.Report(new DeviceFlowState(DeviceFlowStateKind.Starting, null, null, null, null, null));

        if (!_options.HasClientId)
        {
            // No client id means no device code: say so instead of sending a request that cannot work.
            return Fail(progress, GitHubError.Create(
                GitHubErrorKind.NotConfigured,
                LogOperations.AuthDeviceFlow,
                GitHubOAuthOptions.ClientIdVariable + " is not set, so no OAuth app is configured."));
        }

        DeviceCodePayload code;

        try
        {
            code = await RequestDeviceCodeAsync(scopes, ct).ConfigureAwait(false);
        }
        catch (GitHubException failure)
        {
            return Fail(progress, failure.Error);
        }

        var interval = TimeSpan.FromSeconds(code.Interval is > 0 ? code.Interval.Value : DefaultIntervalSeconds);
        var expiresAt = _utcNow().AddSeconds(code.ExpiresIn is > 0 ? code.ExpiresIn.Value : DefaultExpiresInSeconds);

        progress.Report(DeviceFlowState.CodeReady(
            code.UserCode!,
            code.VerificationUri ?? GitHubEndpoints.VerificationUrl,
            expiresAt,
            (int)interval.TotalSeconds));

        var maxPolls = (int)Math.Ceiling((expiresAt - _utcNow()).TotalSeconds / interval.TotalSeconds) + PollSlack;

        for (var poll = 0; poll < maxPolls; poll++)
        {
            if (_utcNow() >= expiresAt)
            {
                break;
            }

            await _delay(interval, ct).ConfigureAwait(false);

            TokenPayload reply;

            try
            {
                reply = await PollForTokenAsync(code.DeviceCode!, ct).ConfigureAwait(false);
            }
            catch (GitHubException failure)
            {
                return Fail(progress, failure.Error);
            }

            if (reply.AccessToken is { Length: > 0 })
            {
                return await CompleteSignInAsync(reply, progress, ct).ConfigureAwait(false);
            }

            switch (reply.Error)
            {
                case "authorization_pending":
                    progress.Report(DeviceFlowState.Waiting((int)interval.TotalSeconds));
                    break;

                case "slow_down":
                    // GitHub adds five seconds and sends the interval it now wants.
                    interval = TimeSpan.FromSeconds(reply.Interval is > 0 ? reply.Interval.Value : interval.TotalSeconds + 5);
                    progress.Report(DeviceFlowState.SlowDown((int)interval.TotalSeconds));
                    break;

                case "expired_token":
                    progress.Report(DeviceFlowState.Expired());
                    return AuthResult.Failure(GitHubError.Create(
                        GitHubErrorKind.Auth,
                        LogOperations.AuthDeviceFlow,
                        "expired_token"));

                case "access_denied":
                    return Fail(progress, GitHubError.Create(
                        GitHubErrorKind.Auth,
                        LogOperations.AuthDeviceFlow,
                        "access_denied"));

                case "device_flow_disabled":
                case "incorrect_client_credentials":
                    return Fail(progress, GitHubError.Create(
                        GitHubErrorKind.NotConfigured,
                        LogOperations.AuthDeviceFlow,
                        reply.Error + ": " + (reply.ErrorDescription ?? "the app registration rejects the device flow.")));

                case "incorrect_device_code":
                case "unsupported_grant_type":
                default:
                    return Fail(progress, GitHubError.Create(
                        GitHubErrorKind.Unknown,
                        LogOperations.AuthDeviceFlow,
                        (reply.Error ?? "no_token") + ": " + (reply.ErrorDescription ?? "the token request was not answered with a token.")));
            }
        }

        progress.Report(DeviceFlowState.Expired());
        return AuthResult.Failure(GitHubError.Create(
            GitHubErrorKind.Auth,
            LogOperations.AuthDeviceFlow,
            "expired_token"));
    }

    /// <inheritdoc />
    public async Task<AuthResult> SignInWithTokenAsync(string token, CancellationToken ct)
    {
        var trimmed = token?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
        {
            return AuthResult.Failure(GitHubError.Create(
                GitHubErrorKind.Auth,
                LogOperations.AuthToken,
                "The pasted token is empty."));
        }

        try
        {
            // The token is only accepted after GitHub itself confirms it: GET /user with this token.
            var (user, scopes) = await ReadAuthenticatedUserAsync(trimmed, ct).ConfigureAwait(false);

            var stored = new StoredToken(
                AccountIdFor(user.Login!),
                user.Login!,
                trimmed,
                scopes,
                null);

            await PersistSessionAsync(stored, LogOperations.AuthToken, ct).ConfigureAwait(false);
            _logger.Info(LogOperations.AuthToken, LogMessages.SignedIn, stored.Login);

            return AuthResult.Success(ToAccountInfo(user));
        }
        catch (GitHubException failure)
        {
            return AuthResult.Failure(failure.Error);
        }
    }

    /// <summary>
    /// Imports an authenticated session from the local GitHub CLI (<c>gh auth token</c>) and validates
    /// it against GitHub before saving it to the encrypted token store.
    /// </summary>
    public async Task<AuthResult> SignInWithCliAsync(GitHubCliTokenReader reader, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var token = await reader.TryReadTokenAsync(ct).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(token))
        {
            return AuthResult.Failure(GitHubError.Create(
                GitHubErrorKind.NotConfigured,
                LogOperations.AuthCli,
                "GitHub CLI is not installed or not authenticated."));
        }

        return await SignInWithTokenAsync(token, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<AccountInfo?> GetCurrentAsync(CancellationToken ct)
    {
        var stored = await LoadCurrentTokenAsync(ct).ConfigureAwait(false);

        if (stored is null || IsIrrecoverablyExpired(stored))
        {
            return null;
        }

        return new AccountInfo(stored.Login, null, null, null);
    }

    /// <summary>
    /// Restores the saved session at startup. If an expiring access token has a refresh token, it is
    /// renewed through <paramref name="tokenProvider"/>. If the machine is offline, the saved account is
    /// still restored so the shell opens without forcing a new sign-in.
    /// </summary>
    public async Task<SessionRestoreResult> RestoreSessionAsync(IAccessTokenProvider? tokenProvider, CancellationToken ct)
    {
        var stored = await LoadCurrentTokenAsync(ct).ConfigureAwait(false);

        if (stored is null)
        {
            return SessionRestoreResult.None;
        }

        if (IsIrrecoverablyExpired(stored))
        {
            return SessionRestoreResult.SessionExpired;
        }

        if (tokenProvider is not null && NeedsRefresh(stored))
        {
            try
            {
                await tokenProvider.GetTokenAsync(ct).ConfigureAwait(false);
            }
            catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.Auth)
            {
                _logger.Warning(LogOperations.AuthRestore, LogMessages.TokenUnreadable);
                return SessionRestoreResult.SessionExpired;
            }
            catch (Exception)
            {
                // Offline or transient failure: allow the user into the shell rather than forcing sign-in.
            }
        }

        _logger.Info(LogOperations.AuthRestore, LogMessages.SessionRestored, stored.Login);
        return SessionRestoreResult.Restored(new AccountInfo(stored.Login, null, null, null));
    }

    /// <inheritdoc />
    public async Task SignOutAsync()
    {
        var login = _settings.LastAccountLogin;

        if (!string.IsNullOrWhiteSpace(login))
        {
            await _tokens.DeleteAsync(login).ConfigureAwait(false);
        }

        await _settings.SetLastAccountAsync(null, CancellationToken.None).ConfigureAwait(false);
        _logger.Info(LogOperations.AuthSignOut, LogMessages.SignedOut);
    }

    /// <summary>Releases the HTTP client, and with it the handler the caller supplied.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _http.Dispose();
    }

    /// <summary>The account id the token store is keyed by: the login, lowercased.</summary>
    public static string AccountIdFor(string login) => login.Trim().ToLowerInvariant();

    private async Task<DeviceCodePayload> RequestDeviceCodeAsync(IReadOnlyList<string> scopes, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = _options.ClientId,
            // GitHub wants one space-delimited string, not repeated parameters.
            ["scope"] = string.Join(' ', scopes),
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, GitHubEndpoints.DeviceCodeUrl)
        {
            Content = new FormUrlEncodedContent(form),
        };
        GitHubHttp.ApplyOAuthHeaders(request);

        var (response, body) = await GitHubHttp.SendAsync(_http, request, LogOperations.AuthDeviceFlow, ct).ConfigureAwait(false);

        using (response)
        {
            var payload = GitHubPayloads.Parse<DeviceCodePayload>(body);

            if (!GitHubHttp.IsSuccess(response.StatusCode) || payload?.DeviceCode is not { Length: > 0 })
            {
                throw new GitHubException(GitHubErrorClassifier.Classify(response, body, LogOperations.AuthDeviceFlow));
            }

            if (string.IsNullOrEmpty(payload.UserCode))
            {
                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.Unknown,
                    LogOperations.AuthDeviceFlow,
                    "GitHub answered without a user code."));
            }

            return payload;
        }
    }

    private async Task<TokenPayload> PollForTokenAsync(string deviceCode, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = _options.ClientId,
            ["device_code"] = deviceCode,
            ["grant_type"] = DeviceGrantType,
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

            if (payload is null)
            {
                throw new GitHubException(GitHubErrorClassifier.Classify(response, body, LogOperations.AuthDeviceFlow));
            }

            // GitHub answers a pending poll with 200 and an error field, so the status alone says
            // nothing here; a non-success status with no error code is a real transport failure.
            if (!GitHubHttp.IsSuccess(response.StatusCode) && payload.Error is null)
            {
                throw new GitHubException(GitHubErrorClassifier.Classify(response, body, LogOperations.AuthDeviceFlow));
            }

            return payload;
        }
    }

    /// <summary>
    /// Turns a token reply into a stored session. The user is read first, so a token that GitHub will
    /// not accept is never written to disk.
    /// </summary>
    private async Task<AuthResult> CompleteSignInAsync(TokenPayload reply, IProgress<DeviceFlowState> progress, CancellationToken ct)
    {
        UserPayload user;
        IReadOnlyList<string> scopes;

        try
        {
            (user, scopes) = await ReadAuthenticatedUserAsync(reply.AccessToken!, ct).ConfigureAwait(false);
        }
        catch (GitHubException failure)
        {
            return Fail(progress, failure.Error);
        }

        var stored = new StoredToken(
            AccountIdFor(user.Login!),
            user.Login!,
            reply.AccessToken!,
            reply.Scope is { Length: > 0 } ? SplitScopes(reply.Scope) : scopes,
            reply.ExpiresIn is > 0 ? _utcNow().AddSeconds(reply.ExpiresIn.Value) : null,
            reply.RefreshToken,
            reply.RefreshTokenExpiresIn is > 0 ? _utcNow().AddSeconds(reply.RefreshTokenExpiresIn.Value) : null);

        try
        {
            await PersistSessionAsync(stored, LogOperations.AuthDeviceFlow, ct).ConfigureAwait(false);
        }
        catch (GitHubException failure)
        {
            return Fail(progress, failure.Error);
        }

        _logger.Info(LogOperations.AuthDeviceFlow, LogMessages.SignedIn, stored.Login);
        progress.Report(DeviceFlowState.Completed());

        return AuthResult.Success(ToAccountInfo(user));
    }

    private async Task PersistSessionAsync(StoredToken stored, string operation, CancellationToken ct)
    {
        try
        {
            await _tokens.SaveAsync(stored).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.Error(operation, exception);
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                operation,
                "Failed to save the encrypted session token to disk."));
        }

        await _settings.SetLastAccountAsync(stored.Login, ct).ConfigureAwait(false);

        if (_settings.LastSaveFailed)
        {
            _logger.Warning(LogOperations.SettingsSave, LogMessages.SettingsNotSaved);
        }
    }

    private async Task<StoredToken?> LoadCurrentTokenAsync(CancellationToken ct)
    {
        var login = _settings.LastAccountLogin;

        if (!string.IsNullOrWhiteSpace(login))
        {
            var stored = await _tokens.LoadAsync(login).ConfigureAwait(false);
            if (stored is not null)
            {
                return stored;
            }
        }

        // Recovery path: if settings.json was reset or could not be saved, recover the newest valid token file.
        if (_tokens is ProtectedFileTokenStore fileStore)
        {
            var accountIds = await fileStore.ListAccountIdsAsync().ConfigureAwait(false);

            foreach (var accountId in accountIds)
            {
                var recovered = await _tokens.LoadAsync(accountId).ConfigureAwait(false);
                if (recovered is not null)
                {
                    await _settings.SetLastAccountAsync(recovered.Login, ct).ConfigureAwait(false);
                    return recovered;
                }
            }
        }

        return null;
    }

    private bool IsIrrecoverablyExpired(StoredToken stored)
    {
        var now = _utcNow();
        if (stored.ExpiresAt is null || stored.ExpiresAt > now)
        {
            return false;
        }

        if (string.IsNullOrEmpty(stored.RefreshToken))
        {
            return true;
        }

        return stored.RefreshTokenExpiresAt is { } refreshExpires && refreshExpires <= now;
    }

    private bool NeedsRefresh(StoredToken stored) =>
        stored.ExpiresAt is { } expiresAt
        && expiresAt <= _utcNow().AddMinutes(2)
        && !string.IsNullOrEmpty(stored.RefreshToken);

    /// <summary>
    /// GET /user, which is also the only honest way to accept a pasted token: GitHub answers 200 for a
    /// token it will accept and 401 for one it will not.
    /// https://docs.github.com/en/rest/users/users#get-the-authenticated-user
    /// </summary>
    private async Task<(UserPayload User, IReadOnlyList<string> Scopes)> ReadAuthenticatedUserAsync(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(_options.ApiBaseUrl), "user"));
        GitHubHttp.ApplyApiHeaders(request, token, _options.ApiVersion, _options.UserAgent);

        var (response, body) = await GitHubHttp.SendAsync(_http, request, LogOperations.AuthToken, ct).ConfigureAwait(false);

        using (response)
        {
            if (!GitHubHttp.IsSuccess(response.StatusCode))
            {
                throw new GitHubException(GitHubErrorClassifier.Classify(response, body, LogOperations.AuthToken));
            }

            var user = GitHubPayloads.Parse<UserPayload>(body);

            if (user?.Login is not { Length: > 0 })
            {
                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.Unknown,
                    LogOperations.AuthToken,
                    "GitHub accepted the token but returned no login."));
            }

            // The scopes a token carries are echoed in x-oauth-scopes; a token that returns none is
            // still usable for what its token type allows, so an empty list is not a failure.
            var header = GitHubHttp.Header(response, "x-oauth-scopes");
            var scopes = header is { Length: > 0 } ? SplitScopes(header) : Array.Empty<string>();

            return (user, scopes);
        }
    }

    private static IReadOnlyList<string> SplitScopes(string scopes) =>
        scopes.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static AccountInfo ToAccountInfo(UserPayload user)
    {
        var repositories = user.PublicRepos ?? 0;

        if (user.TotalPrivateRepos is { } privateRepositories)
        {
            repositories += privateRepositories;
        }

        return new AccountInfo(user.Login!, user.Name, user.AvatarUrl, repositories);
    }

    private AuthResult Fail(IProgress<DeviceFlowState> progress, GitHubError error)
    {
        progress.Report(DeviceFlowState.Failed(error));
        return AuthResult.Failure(error);
    }
}
