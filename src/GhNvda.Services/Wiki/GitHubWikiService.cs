using System.Net;
using System.Net.Http.Headers;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;

namespace GhNvda.Services.Wiki;

/// <summary>
/// The one wiki read the app can make: the raw Markdown of one page, over HTTPS.
///
/// The address is GitHub's own raw host, not the API host, which is why this service carries its own HTTP
/// client instead of going through <c>IGitHubClient</c>: that client sends every request to api.github.com,
/// and a wiki page is not there. The token is attached the same way it is everywhere else, so a private
/// repository's wiki is read with the account's own permission and nothing more.
///
/// Nothing is guessed about the reply: a page that does not exist is a NotFound, a token that may not read
/// the repository is an Auth or a Permission, and a body the app cannot fetch is a Network failure. The
/// classification is the app's one classifier, so a wiki failure reads like every other failure.
/// </summary>
public sealed class GitHubWikiService : IWikiService, IDisposable
{
    /// <summary>The raw host and the path shape of a wiki page. Nothing else on it is a wiki page.</summary>
    public const string DefaultRawBaseUrl = "https://raw.githubusercontent.com/wiki/";

    /// <summary>
    /// The largest page this app will hold in memory and show. A wiki page past a million characters is not
    /// a page a screen can read; the screen then shows its size and its address instead of half of it.
    /// </summary>
    public const int MaxCharacters = 1_000_000;

    private readonly IAccessTokenProvider _tokens;
    private readonly HttpClient _http;
    private readonly string _rawBaseUrl;
    private bool _disposed;

    /// <summary>
    /// Creates the service. <paramref name="rawBaseUrl"/> and <paramref name="handler"/> exist for the
    /// tests, which point the service at a stub instead of GitHub; the app passes neither.
    /// </summary>
    public GitHubWikiService(
        IAccessTokenProvider tokens,
        string? rawBaseUrl = null,
        HttpMessageHandler? handler = null)
    {
        _tokens = tokens;
        _rawBaseUrl = string.IsNullOrWhiteSpace(rawBaseUrl) ? DefaultRawBaseUrl : rawBaseUrl!;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
    }

    /// <inheritdoc />
    public async Task<WikiPage> GetPageAsync(string owner, string name, string pageName, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageName);

        const string Operation = WikiOperations.Page;

        var page = PageName(pageName);
        var url = PageUrl(owner, name, page);
        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);

        HttpResponseMessage response;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            // The size is checked before the body is read, so a page far past what a screen can show is
            // never pulled into memory to find that out.
            response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new GitHubException(GitHubErrorClassifier.Canceled(Operation));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new GitHubException(GitHubErrorClassifier.Transport(exception, Operation), exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.NotFound,
                    Operation,
                    "The wiki page or the repository's wiki was not found."));
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await ReadBodyAsync(response, ct).ConfigureAwait(false);
                throw new GitHubException(GitHubErrorClassifier.Classify(response, body, Operation));
            }

            var declared = response.Content.Headers.ContentLength;

            if (declared.HasValue && declared.Value > MaxCharacters)
            {
                return new WikiPage(
                    owner + "/" + name,
                    page,
                    string.Empty,
                    WebUrl(owner, name, page),
                    (int)Math.Min(declared.Value, int.MaxValue),
                    TooLarge: true);
            }

            var text = await ReadBodyAsync(response, ct).ConfigureAwait(false);

            if (text.Length > MaxCharacters)
            {
                return new WikiPage(
                    owner + "/" + name,
                    page,
                    string.Empty,
                    WebUrl(owner, name, page),
                    text.Length,
                    TooLarge: true);
            }

            return new WikiPage(
                owner + "/" + name,
                page,
                text,
                WebUrl(owner, name, page),
                text.Length,
                TooLarge: false);
        }
    }

    /// <summary>Releases the HTTP client this service owns.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _http.Dispose();
    }

    /// <summary>
    /// The page name as the wiki stores it: no leading or trailing space, spaces as dashes, and the
    /// <c>.md</c> suffix the raw file carries. A name that already ends in <c>.md</c> is left alone, so
    /// pasting a file name from GitHub's own address bar works.
    /// </summary>
    public static string PageName(string pageName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageName);

        var trimmed = pageName.Trim().Trim('/').Replace(' ', '-');

        return trimmed.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? trimmed : trimmed + ".md";
    }

    /// <summary>The raw address of one page. Each segment is escaped, so a name cannot change the path.</summary>
    public string PageUrl(string owner, string name, string page)
    {
        var builder = new System.Text.StringBuilder(_rawBaseUrl.TrimEnd('/'));
        builder.Append('/').Append(Uri.EscapeDataString(owner));
        builder.Append('/').Append(Uri.EscapeDataString(name));
        builder.Append('/').Append(Uri.EscapeDataString(page));

        return builder.ToString();
    }

    /// <summary>
    /// The address a person opens in a browser to read the same page, with the page's own name in the form
    /// GitHub's web interface uses: spaces as dashes and no <c>.md</c> suffix.
    /// </summary>
    public static string WebUrl(string owner, string name, string page)
    {
        var display = page.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            ? page[..^3]
            : page;

        return "https://github.com/"
            + Uri.EscapeDataString(owner) + "/"
            + Uri.EscapeDataString(name) + "/wiki/"
            + Uri.EscapeDataString(display);
    }

    /// <summary>Reads a body the app will hold, or an empty string when the reply carries none.</summary>
    private static async Task<string> ReadBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new GitHubException(GitHubErrorClassifier.Canceled(WikiOperations.Page));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new GitHubException(GitHubErrorClassifier.Transport(exception, WikiOperations.Page), exception);
        }
    }
}
