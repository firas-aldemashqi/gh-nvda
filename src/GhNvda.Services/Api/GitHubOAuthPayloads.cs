using System.Text.Json;
using System.Text.Json.Serialization;

namespace GhNvda.Services.Api;

/// <summary>
/// The device-code reply from step 1. Field names are GitHub's, from the documented JSON form:
/// device_code, user_code, verification_uri, expires_in, interval.
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-1-app-requests-the-device-and-user-verification-codes-from-github
/// </summary>
internal sealed class DeviceCodePayload
{
    [JsonPropertyName("device_code")]
    public string? DeviceCode { get; set; }

    [JsonPropertyName("user_code")]
    public string? UserCode { get; set; }

    [JsonPropertyName("verification_uri")]
    public string? VerificationUri { get; set; }

    /// <summary>Seconds until the device and user codes expire. GitHub documents 900 by default.</summary>
    [JsonPropertyName("expires_in")]
    public int? ExpiresIn { get; set; }

    /// <summary>Minimum seconds between polls. GitHub documents 5 by default.</summary>
    [JsonPropertyName("interval")]
    public int? Interval { get; set; }
}

/// <summary>
/// The token reply from step 3, from a refresh, or from a rejected attempt: the same address answers
/// all three, and a failure carries <c>error</c> instead of <c>access_token</c>.
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-3-app-polls-github-to-check-if-the-user-authorized-the-device
/// https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#refreshing-an-access-token-with-a-refresh-token
/// </summary>
internal sealed class TokenPayload
{
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("token_type")]
    public string? TokenType { get; set; }

    /// <summary>Comma-separated scopes, as GitHub writes them in this reply.</summary>
    [JsonPropertyName("scope")]
    public string? Scope { get; set; }

    /// <summary>Access-token lifetime, present only for an app that issues expiring tokens.</summary>
    [JsonPropertyName("expires_in")]
    public int? ExpiresIn { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("refresh_token_expires_in")]
    public int? RefreshTokenExpiresIn { get; set; }

    /// <summary>One of the documented device-flow error codes when the attempt did not succeed.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("error_description")]
    public string? ErrorDescription { get; set; }

    /// <summary>The new polling interval GitHub sends with a <c>slow_down</c> error.</summary>
    [JsonPropertyName("interval")]
    public int? Interval { get; set; }
}

/// <summary>
/// The authenticated user, the smallest useful part of GET /user: what the account label shows and
/// what tells the app it holds a working token.
/// https://docs.github.com/en/rest/users/users#get-the-authenticated-user
/// </summary>
internal sealed class UserPayload
{
    [JsonPropertyName("login")]
    public string? Login { get; set; }

    [JsonPropertyName("id")]
    public long? Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    [JsonPropertyName("public_repos")]
    public int? PublicRepos { get; set; }

    /// <summary>Only present when the token carries the user scope, which this app always requests.</summary>
    [JsonPropertyName("total_private_repos")]
    public int? TotalPrivateRepos { get; set; }
}

/// <summary>Reads the payloads above, and nothing else, from JSON text.</summary>
internal static class GitHubPayloads
{
    /// <summary>Case-insensitive because GitHub's field names are exact but casing in examples varies.</summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Parses one payload, or returns null when the text is not the expected shape.</summary>
    public static T? Parse<T>(string? text)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
