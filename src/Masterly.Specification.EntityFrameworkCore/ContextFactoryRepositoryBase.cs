using System.Runtime.CompilerServices;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// A repository that creates a fresh context for every operation from an
/// <see cref="IDbContextFactory{TContext}"/>. Use it where a context cannot be shared for the
/// lifetime of a scope, such as Blazor Server components and background services. When nothing needs
/// adjusting, <c>services.AddContextFactoryRepositories&lt;AppDbContext&gt;()</c> registers repositories
/// without a class of your own.
/// </summary>
/// <remarks>
/// Entities are returned detached, because the context that loaded them is disposed before the
/// method returns. Pass them back to <see cref="UpdateAsync"/> to save changes.
/// </remarks>
/// <param name="contextFactory">Creates the context for each operation.</param>
/// <param name="evaluator">The evaluator to use; <see cref="SpecificationEvaluator.Default"/> when omitted.</param>
/// <typeparam name="T">The type of the entities.</typeparam>
/// <typeparam name="TContext">The type of the context.</typeparam>
public abstract class ContextFactoryRepositoryBase<T, TContext>(
    IDbContextFactory<TContext> contextFactory, QueryEvaluator? evaluator = null) : IRepository<T>
    where T : class
    where TContext : DbContext
{
    private readonly IDbContextFactory<TContext> _contextFactory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    /// <inheritdoc />
    public virtual Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) =>
        Run(repository => repository.GetByIdAsync(id, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<T?> FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.FirstOrDefaultAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<TResult?> FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.FirstOrDefaultAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<T?> SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.SingleOrDefaultAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<TResult?> SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.SingleOrDefaultAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<List<T>> ListAsync(CancellationToken cancellationToken = default) =>
        Run(repository => repository.ListAsync(cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<List<T>> ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.ListAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<List<TResult>> ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.ListAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<PagedResult<T>> PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.PageAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<PagedResult<TResult>> PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.PageAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Run(repository => repository.CountAsync(cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.CountAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<bool> AnyAsync(CancellationToken cancellationToken = default) =>
        Run(repository => repository.AnyAsync(cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<bool> AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.AnyAsync(specification, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual IAsyncEnumerable<T> AsAsyncEnumerable(QuerySpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return Stream(specification);
    }

    /// <inheritdoc />
    public virtual Task<T> AddAsync(T entity, CancellationToken cancellationToken = default) =>
        Run(repository => repository.AddAsync(entity, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<T>> AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) =>
        Run(repository => repository.AddRangeAsync(entities, cancellationToken), cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// The given entity is marked modified, and its owned entities are written where they differ from the
    /// database. Related entities are not saved; a reference moved to another row updates the foreign key only.
    /// </remarks>
    public virtual Task<int> UpdateAsync(T entity, CancellationToken cancellationToken = default) =>
        Run(repository => repository.UpdateAsync(entity, cancellationToken), cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// The given entities are marked modified, and their owned entities are written where they differ from the
    /// database. Related entities are not saved; a reference moved to another row updates the foreign key only.
    /// </remarks>
    public virtual Task<int> UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) =>
        Run(repository => repository.UpdateRangeAsync(entities, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> DeleteAsync(T entity, CancellationToken cancellationToken = default) =>
        Run(repository => repository.DeleteAsync(entity, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) =>
        Run(repository => repository.DeleteRangeAsync(entities, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Run(repository => repository.DeleteRangeAsync(specification, cancellationToken), cancellationToken);

    /// <summary>
    /// Every operation saves with its own context, so there is never anything left to save. Always returns zero.
    /// </summary>
    public virtual Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    private async Task<TOutcome> Run<TOutcome>(Func<RepositoryBase<T>, Task<TOutcome>> operation, CancellationToken cancellationToken)
    {
        TContext context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        await using (context.ConfigureAwait(false))
            return await operation(new ContextRepository(context, evaluator)).ConfigureAwait(false);
    }

    private async IAsyncEnumerable<T> Stream(
        QuerySpecification<T> specification, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        TContext context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        await using (context.ConfigureAwait(false))
        {
            IAsyncEnumerable<T> entities = new ContextRepository(context, evaluator).AsAsyncEnumerable(specification);

            await foreach (T entity in entities.WithCancellation(cancellationToken).ConfigureAwait(false))
                yield return entity;
        }
    }

    private sealed class ContextRepository(DbContext context, QueryEvaluator? evaluator) : RepositoryBase<T>(context, evaluator);
}
