using System.Net;
using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Auth;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The device flow, end to end, against a stub transport: the request GitHub documents, the polling it
/// requires, and every error code it documents.
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#device-flow
/// </summary>
public class DeviceFlowTests
{
    private const string DeviceCodeReply =
        """{"device_code":"dev-code-1","user_code":"WDJB-MJHT","verification_uri":"https://github.com/login/device","expires_in":900,"interval":5}""";

    private const string TokenReply =
        """{"access_token":"gho_token_value_abcdefghijklmnop","token_type":"bearer","scope":"repo,user"}""";

    private const string UserReply =
        """{"login":"octocat","id":583231,"name":"The Octocat","avatar_url":"https://avatars.example/u.png","public_repos":8,"total_private_repos":2}""";

    [Fact]
    public async Task DeviceFlow_RequestsTheCodeTheWayGitHubDocumentsIt()
    {
        var (auth, handler, _, _, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, TokenReply)
            .Reply(HttpStatusCode.OK, UserReply);

        await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        var request = handler.Requests[0];

        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://github.com/login/device/code", request.Uri.ToString());
        Assert.Equal("client-123", request.Form("client_id"));
        Assert.Equal(string.Join(' ', AuthScopes.PersonalAccount), request.Form("scope"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.NotNull(request.Header("User-Agent"));
    }

    [Fact]
    public async Task DeviceFlow_PollsWithTheDocumentedGrantTypeAndStoresTheToken()
    {
        var (auth, handler, tokens, settings, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, TokenReply)
            .Reply(HttpStatusCode.OK, UserReply);

        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        var poll = handler.Requests[1];

        Assert.Equal("https://github.com/login/oauth/access_token", poll.Uri.ToString());
        Assert.Equal("urn:ietf:params:oauth:grant-type:device_code", poll.Form("grant_type"));
        Assert.Equal("dev-code-1", poll.Form("device_code"));
        Assert.Equal("client-123", poll.Form("client_id"));

        Assert.True(result.Succeeded);
        Assert.Equal("octocat", result.Account!.Login);
        Assert.Equal("The Octocat", result.Account.DisplayName);
        Assert.Equal(10, result.Account.RepositoryCount);

        var stored = tokens["octocat"];
        Assert.NotNull(stored);
        Assert.Equal("gho_token_value_abcdefghijklmnop", stored!.Token);
        Assert.Equal(new[] { "repo", "user" }, stored.Scopes);
        Assert.Equal("octocat", settings.LastAccountLogin);
    }

    [Fact]
    public async Task DeviceFlow_ShowsTheCodeBeforeItStartsPolling()
    {
        var (auth, handler, _, _, clock, _) = Create();
        var progress = new RecordingProgress<DeviceFlowState>();
        var startedAt = clock.Now;

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, TokenReply)
            .Reply(HttpStatusCode.OK, UserReply);

        await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, progress, CancellationToken.None);

        Assert.Equal(
            new[] { DeviceFlowStateKind.Starting, DeviceFlowStateKind.CodeReady, DeviceFlowStateKind.Completed },
            progress.Reported.Select(state => state.Kind).ToArray());

        var ready = progress.Reported[1];
        Assert.Equal("WDJB-MJHT", ready.UserCode);
        Assert.Equal("https://github.com/login/device", ready.VerificationUri);
        Assert.Equal(5, ready.PollIntervalSeconds);
        Assert.Equal(startedAt.AddSeconds(900), ready.ExpiresAt);
    }

    [Fact]
    public async Task DeviceFlow_WaitsTheIntervalAndSlowsDownWhenGitHubSaysSo()
    {
        var (auth, handler, _, _, _, delay) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, """{"error":"authorization_pending"}""")
            .Reply(HttpStatusCode.OK, """{"error":"slow_down","interval":10}""")
            .Reply(HttpStatusCode.OK, TokenReply)
            .Reply(HttpStatusCode.OK, UserReply);

        var progress = new RecordingProgress<DeviceFlowState>();
        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, progress, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10) }, delay.Waits.ToArray());
        Assert.Contains(progress.Reported, state => state.Kind == DeviceFlowStateKind.WaitingForUser);
        Assert.Contains(progress.Reported, state => state.Kind == DeviceFlowStateKind.SlowDown && state.PollIntervalSeconds == 10);
    }

    [Fact]
    public async Task DeviceFlow_SlowDownWithoutAnIntervalAddsFiveSeconds()
    {
        var (auth, handler, _, _, _, delay) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, """{"error":"slow_down"}""")
            .Reply(HttpStatusCode.OK, TokenReply)
            .Reply(HttpStatusCode.OK, UserReply);

        await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        // GitHub documents slow_down as five extra seconds on the previous interval.
        Assert.Equal(new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10) }, delay.Waits.ToArray());
    }

    [Fact]
    public async Task DeviceFlow_ExpiredCodeReportsExpiryAndStoresNothing()
    {
        var (auth, handler, tokens, settings, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, """{"error":"expired_token"}""");

        var progress = new RecordingProgress<DeviceFlowState>();
        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, progress, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.Auth, result.Error!.Kind);
        Assert.Contains(progress.Reported, state => state.Kind == DeviceFlowStateKind.Expired);
        Assert.Null(tokens["octocat"]);
        Assert.Null(settings.LastAccountLogin);
    }

    [Fact]
    public async Task DeviceFlow_StopsPollingWhenTheCodeLifetimeRunsOut()
    {
        var (auth, handler, _, _, _, _) = Create();

        // A code that lives twenty seconds, and a GitHub that keeps saying "not yet".
        handler.Reply(HttpStatusCode.OK, """{"device_code":"dev-code-1","user_code":"WDJB-MJHT","verification_uri":"https://github.com/login/device","expires_in":20,"interval":5}""");

        for (var i = 0; i < 6; i++)
        {
            handler.Reply(HttpStatusCode.OK, """{"error":"authorization_pending"}""");
        }

        var progress = new RecordingProgress<DeviceFlowState>();
        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, progress, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.Auth, result.Error!.Kind);
        Assert.Contains(progress.Reported, state => state.Kind == DeviceFlowStateKind.Expired);

        // Four polls fit in twenty seconds at five seconds each; the loop must not keep asking.
        Assert.Equal(5, handler.Requests.Count);
    }

    [Fact]
    public async Task DeviceFlow_AccessDeniedIsAFailureNotASignIn()
    {
        var (auth, handler, tokens, _, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, """{"error":"access_denied"}""");

        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.Auth, result.Error!.Kind);
        Assert.Equal(0, tokens.SaveCount);
    }

    [Fact]
    public async Task DeviceFlow_DeviceFlowDisabledPointsAtTheAppSetup()
    {
        var (auth, handler, _, _, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, DeviceCodeReply)
            .Reply(HttpStatusCode.OK, """{"error":"device_flow_disabled","error_description":"device flow is not enabled"}""");

        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.NotConfigured, result.Error!.Kind);
        Assert.Equal(Ar.Error.NotConfigured.Title, ErrorText.Title(result.Error.Kind));
    }

    [Fact]
    public async Task DeviceFlow_WithoutAClientIdNothingIsSentAndTheFailureIsInArabic()
    {
        var (auth, handler, _, _, _, _) = Create(clientId: string.Empty);

        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.NotConfigured, result.Error!.Kind);
        Assert.Empty(handler.Requests);
        Assert.Equal(Ar.Error.NotConfigured.Body, ErrorText.Body(result.Error));
    }

    [Fact]
    public async Task DeviceFlow_ARefusedDeviceCodeRequestIsClassifiedFromItsStatus()
    {
        var (auth, handler, _, _, _, _) = Create();

        handler.Reply(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}""");

        var result = await auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, new RecordingProgress<DeviceFlowState>(), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.Auth, result.Error!.Kind);
        Assert.Equal(401, result.Error.StatusCode);
    }

    private static (GitHubAuthService Auth, StubHttpMessageHandler Handler, FakeTokenStore Tokens, FakeSettings Settings, MutableClock Clock, RecordingDelay Delay) Create(
        string clientId = "client-123")
    {
        var handler = new StubHttpMessageHandler();
        var tokens = new FakeTokenStore();
        var settings = new FakeSettings();
        var clock = new MutableClock();
        var delay = new RecordingDelay(clock);
        var logger = new FakeLogger();

        var auth = new GitHubAuthService(
            new GitHubOAuthOptions(clientId),
            tokens,
            settings,
            logger,
            handler,
            delay.Delay,
            clock.Read);

        return (auth, handler, tokens, settings, clock, delay);
    }
}
