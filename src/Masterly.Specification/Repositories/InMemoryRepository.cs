using System.Reflection;
using System.Runtime.CompilerServices;

namespace Masterly.Specification;

/// <summary>
/// A repository that keeps its entities in memory. It evaluates query specifications exactly as
/// <see cref="QuerySpecification{T}.Evaluate"/> does, which makes it a faithful stand-in for a
/// database-backed repository in tests, and a simple store for small sets of data.
/// </summary>
/// <remarks>
/// It is safe to use from several threads. Options that only mean something to a database, such
/// as includes and tracking, are ignored.
/// </remarks>
/// <typeparam name="T">The type of the entities.</typeparam>
public class InMemoryRepository<T> : IRepository<T>
    where T : class
{
    private readonly List<T> _entities;
    private readonly Func<T, object?> _keySelector;

#if NET9_0_OR_GREATER
    private readonly Lock _gate = new();
#else
    private readonly object _gate = new();
#endif

    /// <summary>
    /// Creates a repository, optionally seeded with entities.
    /// </summary>
    /// <param name="entities">The entities to start with.</param>
    /// <param name="keySelector">
    /// Returns the key of an entity, for <see cref="GetByIdAsync"/>. When omitted, a public
    /// property named <c>Id</c> is used.
    /// </param>
    public InMemoryRepository(IEnumerable<T>? entities = null, Func<T, object?>? keySelector = null)
    {
        _entities = entities is null ? [] : [.. entities];
        _keySelector = keySelector ?? DefaultKeySelector.Value;
    }

    /// <inheritdoc />
    public Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(Snapshot().FirstOrDefault(entity => Equals(_keySelector(entity), id)));
    }

    /// <inheritdoc />
    public Task<T?> FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.Evaluate(items).FirstOrDefault());

    /// <inheritdoc />
    public Task<TResult?> FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.Evaluate(items).FirstOrDefault());

    /// <inheritdoc />
    public Task<T?> SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.Evaluate(items).SingleOrDefault());

    /// <inheritdoc />
    public Task<TResult?> SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.Evaluate(items).SingleOrDefault());

    /// <inheritdoc />
    public Task<List<T>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(Snapshot());
    }

    /// <inheritdoc />
    public Task<List<T>> ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.Evaluate(items).ToList());

    /// <inheritdoc />
    public Task<List<TResult>> ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.Evaluate(items).ToList());

    /// <inheritdoc />
    public Task<PagedResult<T>> PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.ToPagedResult(items));

    /// <inheritdoc />
    public Task<PagedResult<TResult>> PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => query.ToPagedResult(items.AsQueryable()));

    /// <inheritdoc />
    public Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            return Task.FromResult(_entities.Count);
    }

    /// <inheritdoc />
    public Task<int> CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => items.Count(query.IsSatisfiedBy));

    /// <inheritdoc />
    public Task<bool> AnyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            return Task.FromResult(_entities.Count > 0);
    }

    /// <inheritdoc />
    public Task<bool> AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Read(specification, cancellationToken, static (items, query) => items.Any(query.IsSatisfiedBy));

    /// <inheritdoc />
    public IAsyncEnumerable<T> AsAsyncEnumerable(QuerySpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return Stream(specification);
    }

    /// <inheritdoc />
    public Task<T> AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            _entities.Add(entity);

        return Task.FromResult(entity);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);
        cancellationToken.ThrowIfCancellationRequested();

        List<T> added = [.. entities];

        lock (_gate)
            _entities.AddRange(added);

        return Task.FromResult<IReadOnlyList<T>>(added);
    }

    /// <summary>
    /// Entities are held by reference, so a change to one is already visible; this reports whether
    /// the entity is in the repository.
    /// </summary>
    public Task<int> UpdateAsync(T entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            return Task.FromResult(_entities.Contains(entity) ? 1 : 0);
    }

    /// <inheritdoc cref="UpdateAsync" />
    public Task<int> UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            return Task.FromResult(entities.Count(_entities.Contains));
    }

    /// <inheritdoc />
    public Task<int> DeleteAsync(T entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            return Task.FromResult(_entities.Remove(entity) ? 1 : 0);
    }

    /// <inheritdoc />
    public Task<int> DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
            return Task.FromResult(entities.Count(_entities.Remove));
    }

    /// <inheritdoc />
    public Task<int> DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        cancellationToken.ThrowIfCancellationRequested();

        // Matches are decided over a snapshot first, so a specification that throws leaves the store untouched.
        HashSet<T> matches = new(Snapshot().Where(specification.IsSatisfiedBy), ReferenceEqualityComparer.Instance);

        lock (_gate)
            return Task.FromResult(_entities.RemoveAll(matches.Contains));
    }

    /// <summary>
    /// Nothing is pending in memory, so this always reports zero.
    /// </summary>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(0);
    }

    private List<T> Snapshot()
    {
        lock (_gate)
            return [with(capacity: _entities.Count), .. _entities];
    }

    // Queries run over a snapshot taken under the lock, so a specification's own code never runs
    // while the lock is held and a concurrent change cannot break an enumeration.
    private Task<TOutcome> Read<TQuery, TOutcome>(
        TQuery specification, CancellationToken cancellationToken, Func<List<T>, TQuery, TOutcome> read)
        where TQuery : QuerySpecification<T>
    {
        ArgumentNullException.ThrowIfNull(specification);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(read(Snapshot(), specification));
    }

    private async IAsyncEnumerable<T> Stream(
        QuerySpecification<T> specification, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (T entity in specification.Evaluate(Snapshot()))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return entity;
            await Task.Yield();
        }
    }

    private static class DefaultKeySelector
    {
        public static readonly Func<T, object?> Value = Create();

        private static Func<T, object?> Create()
        {
            PropertyInfo? id = typeof(T).GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);

            return id is null
                ? static _ => throw new InvalidOperationException(
                    $"{typeof(T).Name} has no public Id property. Pass a key selector to the repository to use GetByIdAsync.")
                : id.GetValue;
        }
    }
}
