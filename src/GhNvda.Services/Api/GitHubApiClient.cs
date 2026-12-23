using System.Net;
using System.Text;
using System.Text.Json;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Api;

/// <summary>
/// The one transport to GitHub. GraphQL carries the reads, REST carries the writes and the few
/// endpoints GraphQL does not cover, and both share this HTTP layer: one place attaches the token and
/// the three required headers, one place classifies a failure, one place decides whether a request may
/// be retried, and one place records the rate-limit figures the status bar shows.
///
/// What it will not do:
///   it never retries a write, because a retried POST can create the same issue twice;
///   it never retries a GraphQL mutation, for the same reason;
///   it never sleeps for minutes inside a request: a rate limit that clears later than
///   <see cref="MaxRetryWait"/> is reported to the user with the reset time instead of freezing the app.
///
/// The retry rules are GitHub's:
/// https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api#handle-rate-limit-errors-appropriately
/// https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api#exceeding-the-rate-limit
/// </summary>
public sealed class GitHubApiClient : IGitHubClient, IDisposable
{
    /// <summary>One original attempt plus two retries.</summary>
    private const int MaxAttempts = 3;

    /// <summary>How many conditional GET bodies are kept for their ETag.</summary>
    private const int MaxCacheEntries = 128;

    /// <summary>The longest wait a request will sit through; past this the failure is reported instead.</summary>
    private static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IAccessTokenProvider _tokens;
    private readonly IOperationRunner _runner;
    private readonly IAppLogger _logger;
    private readonly GitHubApiOptions _options;
    private readonly HttpClient _http;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Dictionary<string, CachedBody> _cache = new(StringComparer.Ordinal);
    private readonly Queue<string> _cacheOrder = new();

    private RateLimitSnapshot _rateLimit = RateLimitSnapshot.Unknown;
    private ConnectionStatus _connection = ConnectionStatus.Unknown;
    private bool _disposed;

    /// <summary>Creates the client. <paramref name="handler"/> is what makes it testable without a network.</summary>
    public GitHubApiClient(
        IAccessTokenProvider tokens,
        IOperationRunner runner,
        IAppLogger logger,
        GitHubApiOptions? options = null,
        HttpMessageHandler? handler = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<DateTimeOffset>? utcNow = null)
    {
        _tokens = tokens;
        _runner = runner;
        _logger = logger;
        _options = options ?? new GitHubApiOptions();
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _delay = delay ?? ((wait, token) => Task.Delay(wait, token));
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public RateLimitSnapshot RateLimit => Volatile.Read(ref _rateLimit);

    /// <inheritdoc />
    public ConnectionStatus Connection => Volatile.Read(ref _connection);

    /// <inheritdoc />
    public Task<T> QueryAsync<T>(string query, object? variables, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        // A query is safe to repeat; a mutation is not, and the document itself says which it is.
        var retryable = !IsMutation(query);

        return _runner.RunAsync(
            LogOperations.ApiGraphQl,
            token => ExecuteGraphQlAsync<T>(query, variables, retryable, token),
            ct);
    }

    /// <inheritdoc />
    public Task<T> GetAsync<T>(string path, IReadOnlyDictionary<string, string?>? query, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return _runner.RunAsync(
            LogOperations.ApiRestGet,
            token => ExecuteGetAsync<T>(path, query, token),
            ct);
    }

    /// <inheritdoc />
    public Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return _runner.RunAsync(
            LogOperations.ApiRestSend,
            token => ExecuteSendAsync<T>(method, path, body, token),
            ct);
    }

    /// <summary>Releases the HTTP client, and with it the handler the caller supplied.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _http.Dispose();
    }

    private async Task<T> ExecuteGraphQlAsync<T>(string query, object? variables, bool retryable, CancellationToken ct)
    {
        const string Operation = LogOperations.ApiGraphQl;

        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);
        var payload = JsonSerializer.Serialize(new GraphQlRequest(query, variables), Json);

        var response = await SendWithRetryAsync(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, _options.GraphQlUrl)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json"),
                };
                GitHubHttp.ApplyApiHeaders(request, token, _options.ApiVersion, _options.UserAgent);
                return request;
            },
            retryable,
            Operation,
            (response, body, operation) => GitHubErrorClassifier.ClassifyGraphQl(response.StatusCode, body, operation),
            ct).ConfigureAwait(false);

        var envelope = Deserialize<GraphQlEnvelope<T>>(response.Body, Operation);

        if (envelope.Errors is { Count: > 0 })
        {
            throw new GitHubException(GitHubErrorClassifier.ClassifyGraphQl(response.Status, response.Body, Operation));
        }

        if (envelope.Data is null)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                Operation,
                "GitHub answered without data and without an error."));
        }

        return envelope.Data;
    }

    private async Task<T> ExecuteGetAsync<T>(string path, IReadOnlyDictionary<string, string?>? query, CancellationToken ct)
    {
        const string Operation = LogOperations.ApiRestGet;

        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);
        var url = BuildUrl(path, query);
        var cached = Lookup(url);

        var response = await SendWithRetryAsync(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                GitHubHttp.ApplyApiHeaders(request, token, _options.ApiVersion, _options.UserAgent);

                // A conditional request that answers 304 does not count against the primary rate
                // limit when it is authenticated, which is why every read asks conditionally.
                // https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api#use-conditional-requests
                if (cached is { ETag.Length: > 0 })
                {
                    request.Headers.TryAddWithoutValidation("If-None-Match", cached.ETag);
                }

                return request;
            },
            retryable: true,
            Operation,
            GitHubErrorClassifier.Classify,
            ct).ConfigureAwait(false);

        if (response.Status == HttpStatusCode.NotModified)
        {
            if (cached is not null)
            {
                return Deserialize<T>(cached.Body, Operation);
            }

            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                Operation,
                "GitHub answered 304 but no body was cached for it."));
        }

        if (response.ETag is { Length: > 0 })
        {
            Remember(url, response.ETag, response.Body);
        }

        return Deserialize<T>(response.Body, Operation);
    }

    private async Task<T> ExecuteSendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        const string Operation = LogOperations.ApiRestSend;

        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);
        var url = BuildUrl(path, null);
        var json = body is null ? null : JsonSerializer.Serialize(body, Json);

        var response = await SendWithRetryAsync(
            () =>
            {
                var request = new HttpRequestMessage(method, url);
                GitHubHttp.ApplyApiHeaders(request, token, _options.ApiVersion, _options.UserAgent);

                if (json is not null)
                {
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                }

                return request;
            },
            retryable: false,
            Operation,
            GitHubErrorClassifier.Classify,
            ct).ConfigureAwait(false);

        // A write changed something, so anything cached about it is no longer the truth.
        ClearCache();

        if (string.IsNullOrWhiteSpace(response.Body))
        {
            return default!;
        }

        return Deserialize<T>(response.Body, Operation);
    }

    /// <summary>
    /// Sends one request and applies the retry rules. A request is rebuilt for every attempt because
    /// an HttpRequestMessage cannot be sent twice.
    /// </summary>
    private async Task<ApiResponse> SendWithRetryAsync(
        Func<HttpRequestMessage> createRequest,
        bool retryable,
        string operation,
        Func<HttpResponseMessage, string?, string, GitHubError> classify,
        CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = createRequest();

            HttpResponseMessage response;

            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);

                // Something answered, whatever it said: a 404 or a 500 is still GitHub talking to us.
                MarkAnswered();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw new GitHubException(GitHubErrorClassifier.Canceled(operation));
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
            {
                if (retryable && attempt < MaxAttempts)
                {
                    await WaitBeforeRetryAsync(Backoff(attempt), operation, ct).ConfigureAwait(false);
                    continue;
                }

                // The request never got an answer. That, and only that, is what "no connection" means.
                MarkUnreachable();

                throw new GitHubException(GitHubErrorClassifier.Transport(exception, operation), exception);
            }

            using (response)
            {
                UpdateRateLimit(response);

                string body;
                try
                {
                    body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw new GitHubException(GitHubErrorClassifier.Canceled(operation));
                }

                var status = response.StatusCode;

                if (GitHubHttp.IsSuccess(status) || status == HttpStatusCode.NotModified)
                {
                    return new ApiResponse(status, body, response.Headers.ETag?.Tag);
                }

                var error = classify(response, body, operation);

                if (retryable && attempt < MaxAttempts && TryGetRetryWait(response, error, attempt, out var wait))
                {
                    await WaitBeforeRetryAsync(wait, operation, ct).ConfigureAwait(false);
                    continue;
                }

                throw new GitHubException(error);
            }
        }
    }

    /// <summary>
    /// How long to wait before repeating a request, and whether repeating it at all is worth it.
    /// GitHub's order: retry-after first, then the primary reset, then a minute for a secondary limit
    /// with no headers. A wait longer than <see cref="MaxRetryWait"/> is not a retry, it is a failure
    /// the user should see with the reset time in it.
    /// </summary>
    private bool TryGetRetryWait(HttpResponseMessage response, GitHubError error, int attempt, out TimeSpan wait)
    {
        wait = TimeSpan.Zero;

        if (error.Kind == GitHubErrorKind.RateLimit)
        {
            var retryAfter = GitHubHttp.HeaderNumber(response, "retry-after");

            if (retryAfter is > 0)
            {
                wait = TimeSpan.FromSeconds(retryAfter.Value);
            }
            else if (GitHubHttp.HeaderNumber(response, "x-ratelimit-remaining") == 0
                && GitHubHttp.HeaderNumber(response, "x-ratelimit-reset") is { } reset)
            {
                wait = DateTimeOffset.FromUnixTimeSeconds(reset) - _utcNow();
            }
            else
            {
                wait = TimeSpan.FromSeconds(60);
            }

            return wait > TimeSpan.Zero && wait <= MaxRetryWait;
        }

        if (error.Kind == GitHubErrorKind.Unknown && error.StatusCode is >= 500 or 408)
        {
            wait = Backoff(attempt);
            return true;
        }

        return false;
    }

    private async Task WaitBeforeRetryAsync(TimeSpan wait, string operation, CancellationToken ct)
    {
        _logger.Warning(operation, LogMessages.RetryScheduled, (int)Math.Ceiling(wait.TotalSeconds));
        await _delay(wait, ct).ConfigureAwait(false);
    }

    /// <summary>One second, then two: short, predictable, and never longer than the request timeout.</summary>
    private static TimeSpan Backoff(int attempt) => TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));

    /// <summary>Records that GitHub answered, so the status bar can stop claiming otherwise.</summary>
    private void MarkAnswered() => Volatile.Write(ref _connection, ConnectionStatus.Online(_utcNow()));

    /// <summary>Records that the request never reached GitHub, keeping the time of the last real answer.</summary>
    private void MarkUnreachable() =>
        Volatile.Write(ref _connection, ConnectionStatus.Offline(_connection.LastAnswerAt, GitHubErrorKind.Network));

    private void UpdateRateLimit(HttpResponseMessage response)
    {
        var limit = GitHubHttp.HeaderNumber(response, "x-ratelimit-limit");
        var remaining = GitHubHttp.HeaderNumber(response, "x-ratelimit-remaining");

        if (limit is null && remaining is null)
        {
            return;
        }

        var current = _rateLimit;
        var reset = GitHubHttp.HeaderNumber(response, "x-ratelimit-reset");
        var resource = GitHubHttp.Header(response, "x-ratelimit-resource") ?? current.Resource;

        var snapshot = new RateLimitSnapshot(
            limit ?? current.Limit,
            remaining ?? current.Remaining,
            reset is null ? current.ResetAt : DateTimeOffset.FromUnixTimeSeconds(reset.Value),
            resource);

        Volatile.Write(ref _rateLimit, snapshot);
    }

    private string BuildUrl(string path, IReadOnlyDictionary<string, string?>? query)
    {
        var builder = new StringBuilder(_options.ApiBaseUrl.TrimEnd('/'));
        builder.Append('/').Append(path.TrimStart('/'));

        if (query is { Count: > 0 })
        {
            var first = true;

            foreach (var pair in query)
            {
                if (pair.Value is null)
                {
                    continue;
                }

                builder.Append(first ? '?' : '&');
                first = false;
                builder.Append(Uri.EscapeDataString(pair.Key));
                builder.Append('=');
                builder.Append(Uri.EscapeDataString(pair.Value));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// True when the document is a mutation. GraphQL documents may start with a keyword or with a
    /// bare selection set; only "mutation" makes the call unsafe to repeat.
    /// </summary>
    private static bool IsMutation(string query)
    {
        var trimmed = query.TrimStart();

        return trimmed.StartsWith("mutation", StringComparison.Ordinal);
    }

    private static T Deserialize<T>(string body, string operation)
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(body, Json);

            if (value is null)
            {
                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.Unknown,
                    operation,
                    "GitHub returned an empty response body."));
            }

            return value;
        }
        catch (JsonException exception)
        {
            throw new GitHubException(
                GitHubError.Create(GitHubErrorKind.Unknown, operation, "The response body was not the expected shape: " + exception.Message),
                exception);
        }
    }

    private CachedBody? Lookup(string url)
    {
        lock (_cache)
        {
            return _cache.TryGetValue(url, out var entry) ? entry : null;
        }
    }

    private void Remember(string url, string etag, string body)
    {
        lock (_cache)
        {
            if (_cache.ContainsKey(url))
            {
                _cache[url] = new CachedBody(etag, body);
                return;
            }

            while (_cache.Count >= MaxCacheEntries && _cacheOrder.Count > 0)
            {
                _cache.Remove(_cacheOrder.Dequeue());
            }

            _cache[url] = new CachedBody(etag, body);
            _cacheOrder.Enqueue(url);
        }
    }

    private void ClearCache()
    {
        lock (_cache)
        {
            _cache.Clear();
            _cacheOrder.Clear();
        }
    }

    /// <summary>What one attempt produced: the status, the body, and the ETag when GitHub sent one.</summary>
    private sealed record ApiResponse(HttpStatusCode Status, string Body, string? ETag);

    /// <summary>A stored response body kept only so a 304 can be answered without a second download.</summary>
    private sealed record CachedBody(string ETag, string Body);
}
