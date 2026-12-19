namespace Masterly.Specification;

/// <summary>
/// Lets a repository be queried with a plain specification, without wrapping it in a query specification first.
/// </summary>
public static class ReadRepositoryExtensions
{
    extension<T>(IEntityLister<T> repository)
        where T : class
    {
        /// <summary>
        /// Returns the entities that satisfy the specification.
        /// </summary>
        public Task<List<T>> ListAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
            repository.ListAsync(AsQuery(specification), cancellationToken);
    }

    extension<T>(IEntityFinder<T> repository)
        where T : class
    {
        /// <summary>
        /// Returns the first entity that satisfies the specification, or null when none does.
        /// </summary>
        public Task<T?> FirstOrDefaultAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
            repository.FirstOrDefaultAsync(AsQuery(specification), cancellationToken);

        /// <summary>
        /// Returns the only entity that satisfies the specification, or null when none does.
        /// </summary>
        /// <exception cref="InvalidOperationException">More than one entity satisfies the specification.</exception>
        public Task<T?> SingleOrDefaultAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
            repository.SingleOrDefaultAsync(AsQuery(specification), cancellationToken);
    }

    extension<T>(IEntityCounter<T> repository)
        where T : class
    {
        /// <summary>
        /// Counts the entities that satisfy the specification.
        /// </summary>
        public Task<int> CountAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
            repository.CountAsync(AsQuery(specification), cancellationToken);

        /// <summary>
        /// Returns whether any entity satisfies the specification.
        /// </summary>
        public Task<bool> AnyAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
            repository.AnyAsync(AsQuery(specification), cancellationToken);
    }

    extension<T>(IWriteRepository<T> repository)
        where T : class
    {
        /// <summary>
        /// Removes every entity that satisfies the specification and returns how many were removed.
        /// </summary>
        public Task<int> DeleteRangeAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
            repository.DeleteRangeAsync(AsQuery(specification), cancellationToken);
    }

    private static QuerySpecification<T> AsQuery<T>(ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return new QuerySpecification<T>().Where(specification);
    }
}
