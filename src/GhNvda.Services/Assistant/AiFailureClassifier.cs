namespace GhNvda.Services.Assistant;

/// <summary>
/// Turns an HTTP answer or a transport exception into one <see cref="AiFailureKind"/>. This is the only
/// place that reads a status code, so every provider classifies the same way and the session's fallback
/// rules have one vocabulary to work with.
///
/// The provider's own words are kept in <see cref="AiFailure.Detail"/> for the log and are never shown:
/// the app is Arabic only, and a raw API message on screen is the thing this exists to prevent.
/// </summary>
public static class AiFailureClassifier
{
    /// <summary>How much of the provider's answer is kept for the log.</summary>
    private const int DetailLimit = 240;

    /// <summary>Classifies a non-success status code, with the provider's body as evidence.</summary>
    public static AiFailure FromResponse(AiProviderId provider, int statusCode, string? body)
    {
        var detail = Trim(body);

        // The body can say more than the status: Google answers 400 for a bad key, and both providers
        // answer 429 for a spent quota as well as for a burst of requests.
        if (Mentions(body, "api_key_invalid", "api key not valid", "invalid api key"))
        {
            return new AiFailure(AiFailureKind.InvalidKey, statusCode, detail);
        }

        if (Mentions(body, "resource_exhausted", "insufficient_quota", "insufficient credits", "quota exceeded", "credit balance is too low"))
        {
            return new AiFailure(AiFailureKind.Quota, statusCode, detail);
        }

        if (Mentions(body, "permission_denied", "permission denied", "not entitled", "subscription required"))
        {
            return new AiFailure(AiFailureKind.Entitlement, statusCode, detail);
        }

        if (Mentions(body, "model_not_found", "no such model", "model not found", "does not exist"))
        {
            return new AiFailure(AiFailureKind.ModelUnavailable, statusCode, detail);
        }

        return statusCode switch
        {
            400 or 422 => new AiFailure(AiFailureKind.InvalidRequest, statusCode, detail),
            401 => new AiFailure(AiFailureKind.InvalidKey, statusCode, detail),
            402 => new AiFailure(AiFailureKind.Quota, statusCode, detail),
            403 => new AiFailure(AiFailureKind.Entitlement, statusCode, detail),
            404 => new AiFailure(AiFailureKind.ModelUnavailable, statusCode, detail),
            408 => new AiFailure(AiFailureKind.Network, statusCode, detail),
            429 => new AiFailure(AiFailureKind.RateLimited, statusCode, detail),
            >= 500 => new AiFailure(AiFailureKind.Server, statusCode, detail),
            _ => new AiFailure(AiFailureKind.Unknown, statusCode, detail),
        };
    }

    /// <summary>Classifies a transport failure.</summary>
    public static AiFailure FromException(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            AiProviderException provider => provider.Failure,
            OperationCanceledException canceled when !canceled.CancellationToken.IsCancellationRequested =>
                new AiFailure(AiFailureKind.Network, null, canceled.Message),
            OperationCanceledException => new AiFailure(AiFailureKind.Cancelled),
            HttpRequestException http => new AiFailure(AiFailureKind.Network, null, http.Message),
            IOException io => new AiFailure(AiFailureKind.Network, null, io.Message),
            _ => new AiFailure(AiFailureKind.Unknown, null, exception.Message),
        };
    }

    /// <summary>True when any of the needles appears in the body, ignoring case.</summary>
    private static bool Mentions(string? body, params string[] needles)
    {
        if (string.IsNullOrEmpty(body))
        {
            return false;
        }

        foreach (var needle in needles)
        {
            if (body.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The first part of the provider's answer, for the log only.</summary>
    private static string? Trim(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        return body.Length <= DetailLimit ? body : body[..DetailLimit];
    }
}
