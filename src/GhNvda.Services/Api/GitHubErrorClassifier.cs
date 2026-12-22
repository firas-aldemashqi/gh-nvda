using System.Globalization;
using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Logging;

namespace GhNvda.Services.Api;

/// <summary>
/// Turns one HTTP outcome into the closed set of failure kinds the app already has Arabic sentences
/// for, so no screen ever sees a bare status code and no failure arrives unclassified.
///
/// The rules are GitHub's, not invented here:
///   401 means the token is missing, expired or rejected.
///   403 and 429 are the two rate-limit answers; a 403 with no rate-limit evidence is a permission
///   problem instead. https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api#exceeding-the-rate-limit
///   404, 422 and 5xx mean what HTTP says they mean.
/// Every detail string passes through <see cref="SecretRedactor"/> on the way out, because a detail
/// can be an echo of a request body and must never carry a token into a dialog or the log.
/// </summary>
internal static class GitHubErrorClassifier
{
    /// <summary>The longest detail the app keeps from a response body.</summary>
    private const int MaxDetailLength = 600;

    /// <summary>Classifies a REST reply that is not a success.</summary>
    public static GitHubError Classify(HttpResponseMessage response, string? body, string operation)
    {
        var status = (int)response.StatusCode;
        var requestId = Header(response, "x-github-request-id");
        var message = ExtractMessage(body);

        if (status == 401)
        {
            return new GitHubError(GitHubErrorKind.Auth, operation, status, requestId, message);
        }

        if (status is 403 or 429)
        {
            return IsRateLimited(response, status, message)
                ? new GitHubError(GitHubErrorKind.RateLimit, operation, status, requestId, message)
                : new GitHubError(GitHubErrorKind.Permission, operation, status, requestId, message);
        }

        var kind = status switch
        {
            404 => GitHubErrorKind.NotFound,
            422 => GitHubErrorKind.Validation,
            >= 500 => GitHubErrorKind.Unknown,
            _ => GitHubErrorKind.Unknown,
        };

        return new GitHubError(kind, operation, status, requestId, message);
    }

    /// <summary>Classifies a reply to a request that never produced an HTTP response.</summary>
    public static GitHubError Transport(Exception exception, string operation) =>
        new(GitHubErrorKind.Network, operation, null, null, Redact(exception.Message));

    /// <summary>Classifies a request the caller cancelled.</summary>
    public static GitHubError Canceled(string operation) =>
        new(GitHubErrorKind.Canceled, operation, null, null, "The caller cancelled the request.");

    /// <summary>
    /// Classifies a GraphQL reply. GraphQL reports failures inside a 200 body, in an <c>errors</c>
    /// array; GitHub does not document the values of <c>errors[].type</c>, so the type is used when it
    /// is present and the message otherwise, and anything unrecognised stays Unknown rather than being
    /// guessed into a friendlier kind.
    /// https://docs.github.com/en/graphql/guides/forming-calls-with-graphql
    /// </summary>
    public static GitHubError ClassifyGraphQl(HttpStatusCode status, string? body, string operation)
    {
        if ((int)status >= 400)
        {
            return ClassifyGraphQlTransportStatus(status, body, operation);
        }

        var (type, message) = FirstGraphQlError(body);
        var text = string.IsNullOrWhiteSpace(message) ? "GraphQL reported an error." : message!;

        var kind = GitHubErrorKind.Unknown;

        if (Contains(type, "RATE_LIMITED") || Contains(text, "rate limit") || Contains(text, "abuse"))
        {
            kind = GitHubErrorKind.RateLimit;
        }
        else if (Contains(type, "NOT_FOUND") || Contains(text, "Could not resolve to"))
        {
            kind = GitHubErrorKind.NotFound;
        }
        else if (Contains(type, "FORBIDDEN") || Contains(text, "not accessible") || Contains(text, "Resource not accessible"))
        {
            kind = GitHubErrorKind.Permission;
        }
        else if (Contains(type, "UNAUTHORIZED") || Contains(text, "Bad credentials"))
        {
            kind = GitHubErrorKind.Auth;
        }
        else if (Contains(type, "UNPROCESSABLE") || Contains(text, "was submitted"))
        {
            kind = GitHubErrorKind.Validation;
        }

        return new GitHubError(kind, operation, (int)status, null, Redact(text));
    }

    /// <summary>The rate-limit evidence GitHub documents: a 429, no budget left, or a retry-after.</summary>
    private static bool IsRateLimited(HttpResponseMessage response, int status, string message) =>
        status == 429
        || Header(response, "x-ratelimit-remaining") == "0"
        || Header(response, "retry-after") is not null
        || Contains(message, "rate limit")
        || Contains(message, "secondary rate")
        || Contains(message, "abuse detection");

    private static GitHubError ClassifyGraphQlTransportStatus(HttpStatusCode status, string? body, string operation)
    {
        // The transport failed before GraphQL ran: reuse the REST rules on the status alone.
        using var response = new HttpResponseMessage(status);
        return Classify(response, body, operation);
    }

    /// <summary>Reads the first entry of the GraphQL errors array, if there is one.</summary>
    private static (string? Type, string? Message) FirstGraphQlError(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, null);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Array)
            {
                return (null, null);
            }

            foreach (var error in errors.EnumerateArray())
            {
                var type = error.TryGetProperty("type", out var typeValue) && typeValue.ValueKind == JsonValueKind.String
                    ? typeValue.GetString()
                    : null;
                var message = error.TryGetProperty("message", out var messageValue) && messageValue.ValueKind == JsonValueKind.String
                    ? messageValue.GetString()
                    : null;

                return (type, message);
            }

            return (null, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    /// <summary>
    /// The human part of a REST error body: GitHub's own <c>message</c> field when the body is JSON,
    /// the trimmed body otherwise. The result is redacted and length-capped.
    /// </summary>
    private static string ExtractMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("message", out var message)
                && message.ValueKind == JsonValueKind.String)
            {
                return Redact(message.GetString() ?? string.Empty);
            }
        }
        catch (JsonException)
        {
            // Not JSON: fall through to the raw text.
        }

        return Redact(body.Trim());
    }

    /// <summary>One header value, or null. Header names are case-insensitive on the message already.</summary>
    private static string? Header(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values))
        {
            foreach (var value in values)
            {
                return value;
            }
        }

        return null;
    }

    private static bool Contains(string? text, string fragment) =>
        text is not null && text.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    private static string Redact(string? text)
    {
        var safe = SecretRedactor.Redact(text);

        return safe.Length > MaxDetailLength
            ? safe.Substring(0, MaxDetailLength) + "..."
            : safe;
    }
}
