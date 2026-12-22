using System.Net;
using System.Net.Http.Headers;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Api;

/// <summary>
/// The one place an HTTP request actually leaves the process. Both the sign-in calls (on github.com)
/// and the API client (on api.github.com) go through it, so a transport failure is classified the same
/// way everywhere and the token is attached the same way everywhere.
/// </summary>
internal static class GitHubHttp
{
    /// <summary>
    /// Sends one request and reads its body. The caller owns and disposes the response.
    /// Cancellation by the caller becomes a Canceled error; anything else that stops the request
    /// before a response arrives becomes a Network error.
    /// </summary>
    public static async Task<(HttpResponseMessage Response, string Body)> SendAsync(
        HttpClient http,
        HttpRequestMessage request,
        string operation,
        CancellationToken ct)
    {
        HttpResponseMessage response;

        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new GitHubException(GitHubErrorClassifier.Canceled(operation));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new GitHubException(GitHubErrorClassifier.Transport(exception, operation), exception);
        }

        try
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return (response, body);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>The three headers GitHub expects on every API request, plus the token when there is one.</summary>
    public static void ApplyApiHeaders(HttpRequestMessage request, string? token, string apiVersion, string userAgent)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(GitHubEndpoints.RestAccept));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", apiVersion);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);

        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    /// <summary>The OAuth endpoints on github.com: JSON in, JSON out, no API version header needed.</summary>
    public static void ApplyOAuthHeaders(HttpRequestMessage request)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("User-Agent", GitHubEndpoints.UserAgent);
    }

    /// <summary>Reads one response header value, or null when it is absent.</summary>
    public static string? Header(HttpResponseMessage response, string name)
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

    /// <summary>Reads one response header as a number, or null when it is absent or not a number.</summary>
    public static int? HeaderNumber(HttpResponseMessage response, string name) =>
        int.TryParse(Header(response, name), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    /// <summary>True for the statuses that carry a usable payload.</summary>
    public static bool IsSuccess(HttpStatusCode status) => (int)status is >= 200 and < 300;
}
