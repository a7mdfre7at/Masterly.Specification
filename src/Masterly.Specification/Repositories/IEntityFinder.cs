namespace Masterly.Specification;

/// <summary>
/// Finds one entity, by its key or through a query specification. Ask for it instead of
/// <see cref="IReadRepository{T}"/> in code that needs nothing else.
/// </summary>
/// <typeparam name="T">The type of the entities.</typeparam>
public interface IEntityFinder<T>
    where T : class
{
    /// <summary>
    /// Returns the entity with the given key, or null when there is none.
    /// </summary>
    Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the first entity the specification selects, or null when it selects none.
    /// </summary>
    Task<T?> FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the first result the specification selects, or the default value when it selects none.
    /// </summary>
    Task<TResult?> FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the only entity the specification selects, or null when it selects none.
    /// </summary>
    /// <exception cref="InvalidOperationException">The specification selects more than one entity.</exception>
    Task<T?> SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the only result the specification selects, or the default value when it selects none.
    /// </summary>
    /// <exception cref="InvalidOperationException">The specification selects more than one result.</exception>
    Task<TResult?> SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default);
}
