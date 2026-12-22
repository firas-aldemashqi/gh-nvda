using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Auth;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// Session renewal. GitHub issues expiring tokens with a refresh token, and using a refresh token
/// rotates it, so the store must end up holding the new pair and a dead pair must not linger.
/// </summary>
public class TokenRefreshTests
{
    [Fact]
    public async Task AnExpiringToken_IsRenewedBeforeItIsSent()
    {
        var (session, handler, tokens, clock) = Create();

        await tokens.SaveAsync(new StoredToken(
            "octocat",
            "octocat",
            "gho_old_access_token",
            Array.Empty<string>(),
            clock.Now.AddSeconds(30),
            "ghr_old_refresh_token",
            null));

        handler.Reply(HttpStatusCode.OK, """{"access_token":"gho_new_access_token","expires_in":28800,"refresh_token":"ghr_new_refresh_token","refresh_token_expires_in":15897600,"scope":"repo"}""");

        var token = await session.GetTokenAsync(CancellationToken.None);

        Assert.Equal("gho_new_access_token", token);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://github.com/login/oauth/access_token", request.Uri.ToString());
        Assert.Equal("refresh_token", request.Form("grant_type"));
        Assert.Equal("ghr_old_refresh_token", request.Form("refresh_token"));
        Assert.Equal("client-123", request.Form("client_id"));

        var stored = tokens["octocat"]!;
        Assert.Equal("gho_new_access_token", stored.Token);
        Assert.Equal("ghr_new_refresh_token", stored.RefreshToken);
        Assert.Equal(clock.Now.AddSeconds(28800), stored.ExpiresAt);
    }

    [Fact]
    public async Task AHealthyToken_IsSentWithoutAnyRequest()
    {
        var (session, handler, tokens, clock) = Create();

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_live_token", Array.Empty<string>(), clock.Now.AddHours(4), "ghr_refresh", null));

        var token = await session.GetTokenAsync(CancellationToken.None);

        Assert.Equal("gho_live_token", token);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ANeverExpiringToken_IsNeverRenewed()
    {
        var (session, handler, tokens, _) = Create();

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_classic_token", Array.Empty<string>(), null));

        Assert.Equal("gho_classic_token", await session.GetTokenAsync(CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ADeadRefreshToken_IsDeletedAndAsksForASignIn()
    {
        var (session, handler, tokens, clock) = Create();

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_old", Array.Empty<string>(), clock.Now.AddSeconds(5), "ghr_dead", null));

        handler.Reply(HttpStatusCode.OK, """{"error":"bad_refresh_token","error_description":"The refresh token passed is incorrect or expired."}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() => session.GetTokenAsync(CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);
        Assert.Null(tokens["octocat"]);
        Assert.Equal(1, tokens.DeleteCount);
    }

    [Fact]
    public async Task ExpiredWithNoRefreshToken_AsksForASignInInsteadOfSendingIt()
    {
        var (session, handler, tokens, clock) = Create();

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_old", Array.Empty<string>(), clock.Now.AddMinutes(-1)));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => session.GetTokenAsync(CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task NobodySignedIn_IsAnAuthFailure()
    {
        var (session, _, _, _) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() => session.GetTokenAsync(CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Auth, failure.Error.Kind);
    }

    private static (GitHubTokenSession Session, StubHttpMessageHandler Handler, FakeTokenStore Tokens, MutableClock Clock) Create()
    {
        var handler = new StubHttpMessageHandler();
        var tokens = new FakeTokenStore();
        var settings = new FakeSettings { LastAccountLogin = "octocat" };
        var clock = new MutableClock();

        var session = new GitHubTokenSession(
            new GitHubOAuthOptions("client-123"),
            tokens,
            settings,
            new FakeLogger(),
            handler,
            clock.Read);

        return (session, handler, tokens, clock);
    }
}
