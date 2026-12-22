namespace GhNvda.Contracts.Models;

/// <summary>
/// A token as the token store keeps it. Never log this type: <see cref="ToString"/> hides the secret
/// so an accidental log line or a debugger watch cannot leak it.
/// </summary>
public sealed record StoredToken(
    string AccountId,
    string Login,
    string Token,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? ExpiresAt,
    string? RefreshToken = null,
    DateTimeOffset? RefreshTokenExpiresAt = null)
{
    /// <summary>
    /// Redacted on purpose. Do not replace with a generated record ToString.
    /// Both secrets are hidden: a refresh token is as good as an access token to whoever reads it.
    /// </summary>
    public override string ToString() =>
        "StoredToken(AccountId=" + AccountId + ", Login=" + Login + ", Scopes=" + Scopes.Count +
        ", ExpiresAt=" + (ExpiresAt?.ToString("u") ?? "never") +
        ", RefreshToken=" + (RefreshToken is null ? "none" : "[redacted]") +
        ", RefreshTokenExpiresAt=" + (RefreshTokenExpiresAt?.ToString("u") ?? "never") +
        ", Token=[redacted])";
}
