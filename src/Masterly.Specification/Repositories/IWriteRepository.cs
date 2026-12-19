namespace Masterly.Specification;

/// <summary>
/// Adds, changes and removes entities, and cannot be asked to read them. Each change is saved before the
/// method returns.
/// </summary>
/// <typeparam name="T">The type of the entities.</typeparam>
public interface IWriteRepository<T>
    where T : class
{
    /// <summary>
    /// Adds an entity and returns it.
    /// </summary>
    Task<T> AddAsync(T entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds several entities and returns them.
    /// </summary>
    Task<IReadOnlyList<T>> AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the changes made to an entity and returns the number of records written.
    /// </summary>
    Task<int> UpdateAsync(T entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the changes made to several entities and returns the number of records written.
    /// </summary>
    Task<int> UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes an entity and returns the number of records written.
    /// </summary>
    Task<int> DeleteAsync(T entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes several entities and returns the number of records written.
    /// </summary>
    Task<int> DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every entity that matches the specification and returns how many were removed.
    /// Ordering and paging are ignored.
    /// </summary>
    Task<int> DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves changes made outside the other methods and returns the number of records written.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
