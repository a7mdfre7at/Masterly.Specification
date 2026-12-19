namespace Masterly.Specification;

/// <summary>
/// Lists entities through query specifications: all of them, a page at a time or as a stream. Ask for it
/// instead of <see cref="IReadRepository{T}"/> in code that needs nothing else.
/// </summary>
/// <typeparam name="T">The type of the entities.</typeparam>
public interface IEntityLister<T>
    where T : class
{
    /// <summary>
    /// Returns every entity.
    /// </summary>
    Task<List<T>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the entities the specification selects.
    /// </summary>
    Task<List<T>> ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the results the specification selects.
    /// </summary>
    Task<List<TResult>> ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the page the specification selects together with the number of entities that match across all pages.
    /// </summary>
    Task<PagedResult<T>> PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the page of results the specification selects together with the total across all pages.
    /// </summary>
    Task<PagedResult<TResult>> PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Streams the entities the specification selects, without holding them all in memory.
    /// </summary>
    IAsyncEnumerable<T> AsAsyncEnumerable(QuerySpecification<T> specification);
}
