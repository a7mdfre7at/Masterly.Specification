namespace Masterly.Specification;

/// <summary>
/// One page of results together with the size of the whole result set.
/// </summary>
/// <param name="items">The items on this page.</param>
/// <param name="totalCount">The number of items that match the criteria across all pages.</param>
/// <param name="pageNumber">The one-based page number.</param>
/// <param name="pageSize">The maximum number of items per page.</param>
public sealed class PagedResult<T>(IReadOnlyList<T> items, int totalCount, int pageNumber, int pageSize)
{
    /// <summary>
    /// Gets the items on this page.
    /// </summary>
    public IReadOnlyList<T> Items { get; } = items ?? throw new ArgumentNullException(nameof(items));

    /// <summary>
    /// Gets the number of items that match the criteria across all pages.
    /// </summary>
    public int TotalCount { get; } = totalCount;

    /// <summary>
    /// Gets the one-based page number.
    /// </summary>
    public int PageNumber { get; } = pageNumber;

    /// <summary>
    /// Gets the maximum number of items per page.
    /// </summary>
    public int PageSize { get; } = pageSize;

    /// <summary>
    /// Gets the number of pages needed to hold every matching item.
    /// </summary>
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    /// <summary>
    /// Gets a value indicating whether a page follows this one.
    /// </summary>
    public bool HasNextPage => PageNumber < TotalPages;

    /// <summary>
    /// Gets a value indicating whether a page precedes this one.
    /// </summary>
    public bool HasPreviousPage => PageNumber > 1;

    /// <summary>
    /// Returns the same page with each item converted, for example from an entity to a view model.
    /// </summary>
    public PagedResult<TResult> Map<TResult>(Func<T, TResult> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        return new PagedResult<TResult>([.. Items.Select(selector)], TotalCount, PageNumber, PageSize);
    }
}
