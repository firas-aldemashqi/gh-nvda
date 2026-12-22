using System.Net;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Auth;
using GhNvda.Services.Logging;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The pasted-token fallback: a token is only accepted after GitHub itself confirms it, and a rejection
/// is a clear Arabic failure rather than a silent half-session.
/// </summary>
public class TokenSignInTests
{
    private const string UserReply =
        """{"login":"octocat","id":583231,"name":"The Octocat","avatar_url":"https://avatars.example/u.png","public_repos":3}""";

    [Fact]
    public async Task PastedToken_IsValidatedAgainstGetUserBeforeItIsStored()
    {
        var (auth, handler, tokens, settings) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply, ("x-oauth-scopes", "repo, read:org"));

        var result = await auth.SignInWithTokenAsync("  ghp_pasted_token_value  ", CancellationToken.None);

        var request = Assert.Single(handler.Requests);

        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.github.com/user", request.Uri.ToString());
        Assert.Equal("Bearer ghp_pasted_token_value", request.Header("Authorization"));
        Assert.Equal("application/vnd.github+json", request.Header("Accept"));
        Assert.Equal("2026-03-10", request.Header("X-GitHub-Api-Version"));
        Assert.Equal("GhNvda", request.Header("User-Agent"));

        Assert.True(result.Succeeded);
        Assert.Equal("octocat", result.Account!.Login);

        var stored = tokens["octocat"];
        Assert.NotNull(stored);
        Assert.Equal("ghp_pasted_token_value", stored!.Token);
        Assert.Equal(new[] { "repo", "read:org" }, stored.Scopes);
        Assert.Equal("octocat", settings.LastAccountLogin);
    }

    [Fact]
    public async Task PastedToken_RejectedByGitHubIsAnArabicAuthFailureAndIsNotStored()
    {
        var (auth, handler, tokens, settings) = Create();

        handler.Reply(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}""");

        var result = await auth.SignInWithTokenAsync("ghp_rejected_token_value", CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.Auth, result.Error!.Kind);
        Assert.Equal(Ar.Error.Auth.Invalid.Title, ErrorText.Title(result.Error.Kind));
        Assert.Equal(Ar.Error.Auth.Invalid.Body, ErrorText.Body(result.Error));

        Assert.Equal(0, tokens.SaveCount);
        Assert.Null(settings.LastAccountLogin);
    }

    [Fact]
    public async Task PastedToken_EmptyIsRefusedWithoutTouchingTheNetwork()
    {
        var (auth, handler, _, _) = Create();

        var result = await auth.SignInWithTokenAsync("   ", CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.Auth, result.Error!.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SignOut_RemovesTheTokenAndTheRememberedAccount()
    {
        var (auth, handler, tokens, settings) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply);
        await auth.SignInWithTokenAsync("ghp_pasted_token_value", CancellationToken.None);

        await auth.SignOutAsync();

        Assert.Null(tokens["octocat"]);
        Assert.Equal(1, tokens.DeleteCount);
        Assert.Null(settings.LastAccountLogin);
        Assert.Null(await auth.GetCurrentAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetCurrent_ReportsTheStoredAccountWithoutAskingGitHub()
    {
        var (auth, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, UserReply);
        await auth.SignInWithTokenAsync("ghp_pasted_token_value", CancellationToken.None);

        var current = await auth.GetCurrentAsync(CancellationToken.None);

        Assert.NotNull(current);
        Assert.Equal("octocat", current!.Login);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task RejectedToken_NeverReachesTheLogFile()
    {
        using var folder = new TempFolder();

        const string Token = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";
        var handler = new StubHttpMessageHandler();

        // A hostile reply that echoes the token back in its message, which is the shape a leak takes.
        handler.Reply(HttpStatusCode.Unauthorized, """{"message":"Bad credentials for token ghp_abcdefghijklmnopqrstuvwxyz0123456789"}""");

        var log = new FileLogStore(folder.Path);

        var auth = new GitHubAuthService(
            new GitHubOAuthOptions("client-123"),
            new FakeTokenStore(),
            new FakeSettings(),
            log,
            handler);

        var result = await auth.SignInWithTokenAsync(Token, CancellationToken.None);

        // The screen's runner is what writes a failure, so the entry is produced the same way here.
        log.Error(LogOperations.AuthToken, result.Error!);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain(Token, result.Error!.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz", result.Error.Detail, StringComparison.Ordinal);

        var written = string.Join("\n", Directory.GetFiles(folder.Path).Select(File.ReadAllText));
        Assert.Contains("auth.token", written, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, written, StringComparison.Ordinal);
        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz", written, StringComparison.Ordinal);
    }

    private static (GitHubAuthService Auth, StubHttpMessageHandler Handler, FakeTokenStore Tokens, FakeSettings Settings) Create()
    {
        var handler = new StubHttpMessageHandler();
        var tokens = new FakeTokenStore();
        var settings = new FakeSettings();

        var auth = new GitHubAuthService(
            new GitHubOAuthOptions("client-123"),
            tokens,
            settings,
            new FakeLogger(),
            handler);

        return (auth, handler, tokens, settings);
    }
}
