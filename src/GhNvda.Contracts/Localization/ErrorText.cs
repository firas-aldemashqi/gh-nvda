using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Localization;

/// <summary>
/// Turns a classified failure into the Arabic title and sentence the user hears and reads.
/// One pair per kind: a screen never prints a raw English error, and the technical detail goes
/// underneath it in the error dialog and in the log.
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
        var detail = string.IsNullOrWhiteSpace(error.Detail) ? Ar.Common.Unknown : error.Detail;

        return error.Kind switch
        {
            GitHubErrorKind.Auth => Ar.Error.Auth.Invalid.Body,
            GitHubErrorKind.Permission => Ar.Error.Forbidden.Body,
            GitHubErrorKind.NotFound => Ar.Error.NotFound.Body,
            GitHubErrorKind.Validation => Strings.Format(Ar.Error.Validation.Body, detail),
            GitHubErrorKind.RateLimit => Strings.Format(Ar.Error.RateLimit.Body, detail),
            GitHubErrorKind.Network => Ar.Error.Network.Unreachable.Body,
            GitHubErrorKind.Canceled => Ar.Device.Cancelled,
            GitHubErrorKind.NotImplemented => Ar.Error.NotImplemented.Body,
            GitHubErrorKind.NotConfigured => Ar.Error.NotConfigured.Body,
            _ => Strings.Format(Ar.Error.Unknown.Body, detail),
        };
    }
}
