namespace GhNvda.Contracts.Models;

/// <summary>
/// Every failure from the API layer arrives as one of these, already classified.
/// The UI turns <see cref="Kind"/> into an Arabic sentence through <c>ErrorText</c>. <see cref="Detail"/>
/// is developer text in English, from an exception message, an HTTP reason phrase or a status code: it is
/// written to the error log and is never shown or announced, because the app is Arabic only. A test
/// (<c>DeveloperTextTests</c>) fails if a user-visible path reads it.
/// </summary>
public sealed record GitHubError(
    GitHubErrorKind Kind,
    string Operation,
    int? StatusCode,
    string? RequestId,
    string Detail)
{
    /// <summary>Builds an error with no HTTP status, for failures that never reached the network.</summary>
    public static GitHubError Create(GitHubErrorKind kind, string operation, string detail) =>
        new(kind, operation, null, null, detail);
}

/// <summary>
/// The closed set of failure kinds. One Arabic message exists per kind, so a new kind needs a new resource key.
/// </summary>
public enum GitHubErrorKind
{
    /// <summary>The token is missing, expired or rejected (401).</summary>
    Auth,

    /// <summary>The token is valid but the scopes do not allow the call (403 with a scope message).</summary>
    Permission,

    /// <summary>Not found, or not visible to this account (404).</summary>
    NotFound,

    /// <summary>GitHub rejected the request body (422).</summary>
    Validation,

    /// <summary>Rate limit or secondary limit hit (403 or 429).</summary>
    RateLimit,

    /// <summary>The request never reached GitHub, or the reply was not readable.</summary>
    Network,

    /// <summary>The caller cancelled.</summary>
    Canceled,

    /// <summary>The feature exists in the app but its service is not implemented yet.</summary>
    NotImplemented,

    /// <summary>
    /// The app itself is not set up: no OAuth client id is configured, or GitHub reports that the app
    /// registration has no device flow. Nothing the user can retry fixes that, so the message points at
    /// the setup step instead of asking for another attempt.
    /// </summary>
    NotConfigured,

    /// <summary>Anything else, including a bug in the app.</summary>
    Unknown,
}

/// <summary>
/// Thrown by the API and domain services so a screen can catch one type and get a classified error.
/// </summary>
public sealed class GitHubException : Exception
{
    /// <summary>Wraps a classified error.</summary>
    public GitHubException(GitHubError error)
        : base(error.Detail)
    {
        Error = error;
    }

    /// <summary>Wraps a classified error and the exception that caused it.</summary>
    public GitHubException(GitHubError error, Exception? innerException)
        : base(error.Detail, innerException)
    {
        Error = error;
    }

    /// <summary>The classified error this exception carries.</summary>
    public GitHubError Error { get; }
}
