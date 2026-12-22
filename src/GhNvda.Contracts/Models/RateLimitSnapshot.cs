namespace GhNvda.Contracts.Models;

/// <summary>
/// The rate-limit figures GitHub returns in its response headers, as the status bar shows them.
/// <paramref name="Resource"/> is GitHub's own name for the bucket: "core", "graphql", "search".
/// </summary>
public sealed record RateLimitSnapshot(
    int Limit,
    int Remaining,
    DateTimeOffset? ResetAt,
    string Resource)
{
    /// <summary>What the status bar shows before the first response has arrived.</summary>
    public static RateLimitSnapshot Unknown { get; } = new(0, 0, null, "unknown");

    /// <summary>True while the client has never read a real header.</summary>
    public bool IsUnknown => Limit == 0 && Remaining == 0;
}
