using GhNvda.Contracts.Models;

namespace GhNvda.Services.Paging;

/// <summary>
/// The rows a paged list has loaded so far, and the cursor for the next page.
/// It is plain data with no window in it, so the append behaviour that a screen reader depends on
/// (rows are added, never rebuilt, and the position is kept) is tested rather than hoped for.
/// </summary>
/// <typeparam name="T">The row type the screen shows.</typeparam>
public sealed class PagingState<T>
{
    private readonly List<T> _items = new();

    /// <summary>Everything loaded so far, in the order the service returned it.</summary>
    public IReadOnlyList<T> Items => _items;

    /// <summary>The cursor for the next page, or null when the last page has arrived.</summary>
    public string? NextCursor { get; private set; }

    /// <summary>The count the service reported, or the number of loaded rows when it reported none.</summary>
    public int TotalCount { get; private set; }

    /// <summary>True while another page can be fetched.</summary>
    public bool HasMore => NextCursor is not null;

    /// <summary>True before the first page has been appended.</summary>
    public bool IsEmpty => _items.Count == 0;

    /// <summary>True when a page is in flight, so a second request cannot overlap the first.</summary>
    public bool IsLoading { get; set; }

    /// <summary>
    /// Adds one page and returns how many rows it added. Rows are appended, so a reader that is sitting
    /// on row 12 stays on row 12 when rows 51 to 100 arrive underneath it.
    /// </summary>
    public int Append(PagedResult<T> page)
    {
        var added = 0;

        foreach (var item in page.Items)
        {
            _items.Add(item);
            added++;
        }

        NextCursor = page.NextCursor;
        TotalCount = page.TotalCount > 0 ? page.TotalCount : _items.Count;
        return added;
    }

    /// <summary>Drops every loaded row, for a refresh or a filter change.</summary>
    public void Reset()
    {
        _items.Clear();
        NextCursor = null;
        TotalCount = 0;
        IsLoading = false;
    }
}
