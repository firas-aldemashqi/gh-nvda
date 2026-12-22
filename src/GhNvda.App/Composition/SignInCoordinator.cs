using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Auth;

namespace GhNvda.App.Composition;

/// <summary>
/// What the sign-in screen calls. It hides the difference between the placeholder auth service and the
/// real one, and it is the only place that knows whether the demo session exists.
/// </summary>
public interface ISignInCoordinator
{
    /// <summary>True only while the auth service is a placeholder, so the demo button can be offered.</summary>
    bool SupportsDemoSession { get; }

    /// <summary>Runs a device-flow sign-in, reporting each step.</summary>
    Task<AuthResult> ConnectAsync(IProgress<DeviceFlowState> progress, CancellationToken ct);

    /// <summary>Signs in with a pasted token.</summary>
    Task<AuthResult> UseTokenAsync(string token, CancellationToken ct);

    /// <summary>Opens the local session that has no GitHub connection.</summary>
    Task<AuthResult> EnterDemoAsync(CancellationToken ct);
}

/// <summary>
/// The sign-in flow behind the screen. Every attempt goes through the operation runner, so a failed
/// sign-in is in the log with its kind and details before the user sees the message.
/// </summary>
public sealed class SignInCoordinator : ISignInCoordinator
{
    private readonly IAuthService _auth;
    private readonly PlaceholderAuthService? _placeholder;
    private readonly IAppLogger _logger;
    private readonly IOperationRunner _runner;

    /// <summary>Creates the coordinator over whichever auth service the composition root chose.</summary>
    public SignInCoordinator(
        IAuthService auth,
        PlaceholderAuthService? placeholder,
        IAppLogger logger,
        IOperationRunner runner)
    {
        _auth = auth;
        _placeholder = placeholder;
        _logger = logger;
        _runner = runner;
    }

    /// <inheritdoc />
    public bool SupportsDemoSession => _placeholder is not null;

    /// <inheritdoc />
    public async Task<AuthResult> ConnectAsync(IProgress<DeviceFlowState> progress, CancellationToken ct)
    {
        var result = await _runner
            .RunAsync(LogOperations.AuthDeviceFlow, token => _auth.SignInWithDeviceFlowAsync(AuthScopes.PersonalAccount, progress, token), ct)
            .ConfigureAwait(true);

        if (result.Succeeded && result.Account is { } account)
        {
            _logger.Info(LogOperations.AuthDeviceFlow, LogMessages.SignedIn, account.DisplayLabel);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<AuthResult> UseTokenAsync(string token, CancellationToken ct)
    {
        var result = await _runner
            .RunAsync(LogOperations.AuthToken, inner => _auth.SignInWithTokenAsync(token, inner), ct)
            .ConfigureAwait(true);

        if (result.Succeeded && result.Account is { } account)
        {
            _logger.Info(LogOperations.AuthToken, LogMessages.SignedIn, account.DisplayLabel);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<AuthResult> EnterDemoAsync(CancellationToken ct)
    {
        if (_placeholder is null)
        {
            return AuthResult.Failure(GitHubError.Create(
                GitHubErrorKind.NotImplemented,
                LogOperations.AuthDemo,
                "No demo session is available: the real auth service is in place."));
        }

        var result = await _runner
            .RunAsync(LogOperations.AuthDemo, token => _placeholder.SignInDemoAsync(token), ct)
            .ConfigureAwait(true);

        if (result.Account is { } account)
        {
            _logger.Warning(LogOperations.AuthDemo, LogMessages.DemoSession, account.Login);
        }

        return result;
    }
}
