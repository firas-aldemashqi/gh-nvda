using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Auth;

/// <summary>
/// The result of any sign-in attempt. Failure carries a classified error, never a bare message,
/// so the screen can pick the right Arabic sentence and the log records the kind.
/// </summary>
public sealed record AuthResult(bool Succeeded, AccountInfo? Account, GitHubError? Error)
{
    /// <summary>A successful sign-in with the account GitHub returned.</summary>
    public static AuthResult Success(AccountInfo account) => new(true, account, null);

    /// <summary>A failed sign-in.</summary>
    public static AuthResult Failure(GitHubError error) => new(false, null, error);
}
