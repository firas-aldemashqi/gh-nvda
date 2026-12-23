using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Auth;

/// <summary>
/// The demo session, and nothing else. The real sign-in is <see cref="GitHubAuthService"/>.
///
/// It never invents a successful GitHub sign-in: the device flow and the pasted token both come back as
/// a classified "not implemented" failure, which the screen shows in Arabic and the log records. The one
/// thing it does is <see cref="SignInDemoAsync"/>, which opens a local session named "demo" with no
/// GitHub connection at all. The shell shows its banner while that session is open, and the button that
/// starts it exists only while the composition root offers it.
/// </summary>
public sealed class PlaceholderAuthService : IAuthService
{
    /// <summary>The login the demo session reports. It is not a GitHub account.</summary>
    public const string DemoLogin = "demo";

    private AccountInfo? _current;

    /// <inheritdoc />
    public Task<AuthResult> SignInWithDeviceFlowAsync(
        IReadOnlyList<string> scopes,
        IProgress<DeviceFlowState> progress,
        CancellationToken ct)
    {
        progress.Report(new DeviceFlowState(DeviceFlowStateKind.Starting, null, null, null, null, null));
        return Task.FromResult(AuthResult.Failure(NotImplemented("auth.deviceFlow")));
    }

    /// <inheritdoc />
    public Task<AuthResult> SignInWithTokenAsync(string token, CancellationToken ct) =>
        Task.FromResult(AuthResult.Failure(NotImplemented("auth.token")));

    /// <inheritdoc />
    public Task<AccountInfo?> GetCurrentAsync(CancellationToken ct) => Task.FromResult(_current);

    /// <inheritdoc />
    public Task SignOutAsync()
    {
        _current = null;
        return Task.CompletedTask;
    }

    /// <summary>Opens a local session with no GitHub connection. Only the placeholder build offers this.</summary>
    public Task<AuthResult> SignInDemoAsync(CancellationToken ct)
    {
        // The login stays "demo" because the shell and the log compare it, but the label a reader hears is
        // Arabic: the top bar and the sidebar show DisplayLabel, and a Latin word there reads as a leftover.
        _current = new AccountInfo(DemoLogin, Ar.Auth.Demo.AccountLabel, null, 0);
        return Task.FromResult(AuthResult.Success(_current));
    }

    private static GitHubError NotImplemented(string operation) =>
        GitHubError.Create(
            GitHubErrorKind.NotImplemented,
            operation,
            "Placeholder service: the real implementation arrives with WP1.");
}
