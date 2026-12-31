using System.Net;
using System.Security.Cryptography;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Auth;
using GhNvda.Services.Credentials;
using Xunit;

namespace GhNvda.Tests;

public class SessionRestoreAndCliTests
{
    private const string UserJson = """{"login":"octocat","id":1,"name":"The Octocat","public_repos":5}""";

    [Fact]
    public async Task RestoreSessionReturnsSavedAccountWithoutNetworkCall()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var tokens = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        var settings = new FakeSettings { LastAccountLogin = "octocat" };
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_saved_token_1234567890", new[] { "repo" }, clock.Now.AddHours(6)));

        using var handler = new StubHttpMessageHandler();
        using var auth = new GitHubAuthService(new GitHubOAuthOptions("client-id"), tokens, settings, logger, handler, utcNow: () => clock.Now);
        using var session = new GitHubTokenSession(new GitHubOAuthOptions("client-id"), tokens, settings, logger, handler, () => clock.Now);

        var restored = await auth.RestoreSessionAsync(session, CancellationToken.None);

        Assert.False(restored.Expired);
        Assert.NotNull(restored.Account);
        Assert.Equal("octocat", restored.Account!.Login);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RestoreSessionRecoversTokenFileWhenSettingsLostLastAccount()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var tokens = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        var settings = new FakeSettings { LastAccountLogin = null };

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_saved_token_1234567890", new[] { "repo" }, null));

        using var auth = new GitHubAuthService(new GitHubOAuthOptions("client-id"), tokens, settings, logger);

        var restored = await auth.RestoreSessionAsync(null, CancellationToken.None);

        Assert.NotNull(restored.Account);
        Assert.Equal("octocat", restored.Account!.Login);
        Assert.Equal("octocat", settings.LastAccountLogin);
    }

    [Fact]
    public async Task RestoreSessionFlagsExpiredTokenWithNoRefreshToken()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var tokens = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        var settings = new FakeSettings { LastAccountLogin = "octocat" };
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

        await tokens.SaveAsync(new StoredToken("octocat", "octocat", "gho_expired_token_123456", new[] { "repo" }, clock.Now.AddMinutes(-5)));

        using var auth = new GitHubAuthService(new GitHubOAuthOptions("client-id"), tokens, settings, logger, utcNow: () => clock.Now);

        var restored = await auth.RestoreSessionAsync(null, CancellationToken.None);

        Assert.Null(restored.Account);
        Assert.True(restored.Expired);
    }

    [Fact]
    public async Task RestoreSessionRefreshesExpiringTokenAutomatically()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var tokens = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        var settings = new FakeSettings { LastAccountLogin = "octocat" };
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

        await tokens.SaveAsync(new StoredToken(
            "octocat",
            "octocat",
            "gho_old_token_123456",
            new[] { "repo" },
            clock.Now.AddSeconds(30),
            "ghr_refresh_token_123456",
            clock.Now.AddDays(30)));

        using var handler = new StubHttpMessageHandler();
        handler.Reply(HttpStatusCode.OK, """{"access_token":"gho_renewed_token_999999","expires_in":28800,"refresh_token":"ghr_new_refresh_999999","refresh_token_expires_in":15897600}""");

        using var auth = new GitHubAuthService(new GitHubOAuthOptions("client-id"), tokens, settings, logger, handler, utcNow: () => clock.Now);
        using var session = new GitHubTokenSession(new GitHubOAuthOptions("client-id"), tokens, settings, logger, handler, () => clock.Now);

        var restored = await auth.RestoreSessionAsync(session, CancellationToken.None);

        Assert.NotNull(restored.Account);
        Assert.Equal("octocat", restored.Account!.Login);
        var saved = await tokens.LoadAsync("octocat");
        Assert.Equal("gho_renewed_token_999999", saved!.Token);
    }

    [Fact]
    public async Task UnreadableTokenLogsDiagnosticWithoutLeakingSecret()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var writer = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        await writer.SaveAsync(new StoredToken("octocat", "octocat", "gho_super_secret_token_987654", new[] { "repo" }, null));

        var reader = new ProtectedFileTokenStore(directory.Path, new FailingProtector(), logger);
        var loaded = await reader.LoadAsync("octocat");

        Assert.Null(loaded);
        Assert.Contains(LogMessages.TokenUnreadable, logger.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("gho_super_secret_token_987654", logger.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignInWithCliValidatesAndPersistsToken()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var tokens = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        var settings = new FakeSettings();

        using var handler = new StubHttpMessageHandler();
        handler.Reply(HttpStatusCode.OK, UserJson, ("x-oauth-scopes", "repo, user"));

        using var auth = new GitHubAuthService(new GitHubOAuthOptions("client-id"), tokens, settings, logger, handler);
        var cli = new GitHubCliTokenReader(_ => Task.FromResult<string?>("gho_cli_imported_token_123456"));

        var result = await auth.SignInWithCliAsync(cli, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("octocat", result.Account!.Login);
        Assert.Equal("octocat", settings.LastAccountLogin);
        var saved = await tokens.LoadAsync("octocat");
        Assert.Equal("gho_cli_imported_token_123456", saved!.Token);
    }

    [Fact]
    public async Task SignInWithCliReturnsNotConfiguredWhenGhHasNoToken()
    {
        using var directory = new TempFolder();
        var logger = new FakeLogger();
        var tokens = new ProtectedFileTokenStore(directory.Path, new XorProtector(), logger);
        var settings = new FakeSettings();

        using var auth = new GitHubAuthService(new GitHubOAuthOptions("client-id"), tokens, settings, logger);
        var cli = new GitHubCliTokenReader(_ => Task.FromResult<string?>(null), () => false);

        var result = await auth.SignInWithCliAsync(cli, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(GitHubErrorKind.NotConfigured, result.Error!.Kind);
    }

    private sealed class XorProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plaintext) => plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] ciphertext) => ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray();
    }

    private sealed class FailingProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plaintext) => plaintext;
        public byte[] Unprotect(byte[] ciphertext) => throw new CryptographicException("Simulated DPAPI failure");
    }
}
