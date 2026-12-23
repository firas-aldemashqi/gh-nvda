using System.Net.Http;
using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Abstractions;

/// <summary>
/// The single transport every GitHub call goes through. Owned by WP2.
/// GraphQL for reads, REST for writes and for the endpoints GraphQL does not cover;
/// authentication, ETag caching, paging, rate-limit tracking and error classification all live
/// behind this interface, so no caller ever builds an HTTP request itself.
/// </summary>
public interface IGitHubClient
{
    /// <summary>
    /// Runs a GraphQL query or mutation. <paramref name="variables"/> is serialized as-is;
    /// pass null when the query has none.
    /// </summary>
    Task<T> QueryAsync<T>(string query, object? variables, CancellationToken ct);

    /// <summary>
    /// GETs a REST path such as "repos/{owner}/{repo}/issues". The path is relative to the API root;
    /// the client adds the version header, the token and the conditional-request headers.
    /// </summary>
    Task<T> GetAsync<T>(string path, IReadOnlyDictionary<string, string?>? query, CancellationToken ct);

    /// <summary>
    /// Sends a REST write. <paramref name="body"/> is serialized as JSON; pass null for no body.
    /// </summary>
    Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct);

    /// <summary>The most recent rate-limit figures, for the status bar. Never triggers a request.</summary>
    RateLimitSnapshot RateLimit { get; }

    /// <summary>
    /// What the last exchange with GitHub did: answered, never reached, or nothing asked yet. Never triggers
    /// a request, so the status bar can report what happened instead of assuming it.
    /// </summary>
    ConnectionStatus Connection { get; }
}
