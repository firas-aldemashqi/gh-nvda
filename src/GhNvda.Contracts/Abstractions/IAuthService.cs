using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// Sign-in, sign-out and the current account. Owned by WP1.
/// The primary route is the OAuth device flow; a pasted classic token is the fallback.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Starts a device-flow sign-in and reports every step through <paramref name="progress"/>.
    /// Returns only when the flow finished, failed, or the caller cancelled.
    /// </summary>
    Task<AuthResult> SignInWithDeviceFlowAsync(
        IReadOnlyList<string> scopes,
        IProgress<DeviceFlowState> progress,
        CancellationToken ct);

    /// <summary>Signs in with a token the user pasted. Validates it against GitHub before returning success.</summary>
    Task<AuthResult> SignInWithTokenAsync(string token, CancellationToken ct);

    /// <summary>The signed-in account, or null when nobody is signed in.</summary>
    Task<AccountInfo?> GetCurrentAsync(CancellationToken ct);

    /// <summary>Forgets the token for the current account. The token itself is removed from the store.</summary>
    Task SignOutAsync();
}
