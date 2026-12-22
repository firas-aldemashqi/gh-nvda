namespace GhNvda.Contracts.Models;

/// <summary>
/// One page of a list. <paramref name="NextCursor"/> is null on the last page.
/// REST cursors and GraphQL cursors are both carried here; the service decides which one it got.
/// </summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    string? NextCursor,
    int TotalCount)
{
    /// <summary>An empty first page, used when a service has nothing to return.</summary>
    public static PagedResult<T> Empty { get; } = new(Array.Empty<T>(), null, 0);
}

/// <summary>
/// What a caller asks a list service for. The page size stays at or below the GitHub maximum of 100.
/// </summary>
public sealed record PagedRequest(int PageSize = 50, string? Cursor = null)
{
    /// <summary>The first page with the default page size.</summary>
    public static PagedRequest First { get; } = new(50, null);
}
