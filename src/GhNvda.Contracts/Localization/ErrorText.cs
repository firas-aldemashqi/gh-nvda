using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Localization;

/// <summary>
/// Turns a classified failure into the Arabic title and sentence the user hears and reads.
/// One pair per kind. This is the only way a failure becomes words: <see cref="GitHubError.Detail"/> is
/// developer text and never appears here, because the app is Arabic only. The detail, the status code and
/// the exception message stay in the error log, which is where a developer looks.
/// </summary>
public static class ErrorText
{
    /// <summary>The short title for one failure kind.</summary>
    public static string Title(GitHubErrorKind kind) => kind switch
    {
        GitHubErrorKind.Auth => Ar.Error.Auth.Invalid.Title,
        GitHubErrorKind.Permission => Ar.Error.Forbidden.Title,
        GitHubErrorKind.NotFound => Ar.Error.NotFound.Title,
        GitHubErrorKind.Validation => Ar.Error.Validation.Title,
        GitHubErrorKind.RateLimit => Ar.Error.RateLimit.Title,
        GitHubErrorKind.Network => Ar.Error.Network.Timeout.Title,
        GitHubErrorKind.Canceled => Ar.Error.Title,
        GitHubErrorKind.NotImplemented => Ar.Error.NotImplemented.Title,
        GitHubErrorKind.NotConfigured => Ar.Error.NotConfigured.Title,
        _ => Ar.Error.Title,
    };

    /// <summary>The full sentence for a whole error, with its own arguments filled in.</summary>
    public static string Body(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        // No branch reads the failure's developer detail: every sentence is catalog text, and the one
        // sentence that stands in for the detail points at the log instead of printing it.
        return error.Kind switch
        {
            GitHubErrorKind.Auth => Ar.Error.Auth.Invalid.Body,
            GitHubErrorKind.Permission => Ar.Error.Forbidden.Body,
            GitHubErrorKind.NotFound => Ar.Error.NotFound.Body,
            GitHubErrorKind.Validation => Strings.Format(Ar.Error.Validation.Body, Ar.Error.Detail.InLog),
            GitHubErrorKind.RateLimit => Ar.Error.RateLimit.Wait,
            GitHubErrorKind.Network => Ar.Error.Network.Unreachable.Body,
            GitHubErrorKind.Canceled => Ar.Device.Cancelled,
            GitHubErrorKind.NotImplemented => Ar.Error.NotImplemented.Body,
            GitHubErrorKind.NotConfigured => Ar.Error.NotConfigured.Body,
            _ => Ar.Error.Unknown.Plain,
        };
    }
}
