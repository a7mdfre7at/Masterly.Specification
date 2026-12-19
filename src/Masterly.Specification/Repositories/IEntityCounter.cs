namespace Masterly.Specification;

/// <summary>
/// Counts entities, or tells whether there are any, without loading them. Ask for it instead of
/// <see cref="IReadRepository{T}"/> in code that needs nothing else.
/// </summary>
/// <typeparam name="T">The type of the entities.</typeparam>
public interface IEntityCounter<T>
    where T : class
{
    /// <summary>
    /// Counts every entity.
    /// </summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the entities that match the specification. Ordering and paging are ignored.
    /// </summary>
    Task<int> CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether there is any entity.
    /// </summary>
    Task<bool> AnyAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether any entity matches the specification. Ordering and paging are ignored.
    /// </summary>
    Task<bool> AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);
}
