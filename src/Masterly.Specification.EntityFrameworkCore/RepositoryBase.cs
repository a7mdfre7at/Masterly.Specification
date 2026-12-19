using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// A repository over a <see cref="DbContext"/>. Derive from it to adjust how a repository behaves; every
/// method is virtual. When nothing needs adjusting, <c>services.AddRepositories&lt;AppDbContext&gt;()</c>
/// registers repositories without a class of your own.
/// </summary>
/// <example>
/// <code>
/// public class Repository&lt;T&gt;(AppDbContext context) : RepositoryBase&lt;T&gt;(context) where T : class;
///
/// services.AddScoped(typeof(IRepository&lt;&gt;), typeof(Repository&lt;&gt;));
/// services.AddScoped(typeof(IReadRepository&lt;&gt;), typeof(Repository&lt;&gt;));
/// </code>
/// </example>
/// <param name="context">The context to read from and write to.</param>
/// <param name="evaluator">The evaluator to use; <see cref="SpecificationEvaluator.Default"/> when omitted.</param>
/// <typeparam name="T">The type of the entities.</typeparam>
public abstract class RepositoryBase<T>(DbContext context, QueryEvaluator? evaluator = null) : IRepository<T>
    where T : class
{
    /// <summary>
    /// Gets the context the repository works with.
    /// </summary>
    protected DbContext Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>
    /// Gets the evaluator that turns query specifications into queries.
    /// </summary>
    /// <remarks>
    /// On a provider that is not relational, <see cref="LikeSearchStep"/> is replaced with <see cref="SearchStep"/>,
    /// because such a provider does not match <c>EF.Functions.Like</c> patterns literally.
    /// </remarks>
    protected QueryEvaluator Evaluator => field ??= Context.Database.IsRelational()
        ? evaluator ?? SpecificationEvaluator.Default
        : (evaluator ?? SpecificationEvaluator.Default).Replace<LikeSearchStep>(SearchStep.Instance);

    /// <summary>
    /// Gets the query every read starts from. Override it to apply something to all of them.
    /// </summary>
    protected virtual IQueryable<T> Source => Context.Set<T>();

    /// <inheritdoc />
    public virtual async Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default)
    {
        IProperty key = Context.Model.FindEntityType(typeof(T))!.FindPrimaryKey()!.Properties.Single();
        ParameterExpression entity = Expression.Parameter(typeof(T), "e");
        Expression<Func<TId>> value = () => id;
        Expression property = Expression.Call(typeof(EF), nameof(EF.Property), [typeof(TId)], entity, Expression.Constant(key.Name));

        // object.Equals, as EF Core's Find uses, needs no == operator on the key type; EF translates it to
        // false when the two sides differ in type, so a key given as another type keeps the operator.
        Expression<Func<T, bool>> predicate = Expression.Lambda<Func<T, bool>>(
            key.ClrType == typeof(TId)
                ? Expression.Call(typeof(object), nameof(object.Equals), null, Expression.Convert(property, typeof(object)), Expression.Convert(value.Body, typeof(object)))
                : Expression.Equal(property, value.Body),
            entity);

        return await Source.FirstOrDefaultAsync(predicate, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public virtual async Task<T?> FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default)
    {
        if (specification.PostProcessor is null)
            return await Source.WithSpecification(specification, Evaluator).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return (await ListAsync(specification, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    /// <inheritdoc />
    public virtual async Task<TResult?> FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default)
    {
        if (specification.ResultPostProcessor is null)
            return await Source.WithSpecification(specification, Evaluator).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return (await ListAsync(specification, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    /// <inheritdoc />
    public virtual async Task<T?> SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default)
    {
        if (specification.PostProcessor is null)
            return await Source.WithSpecification(specification, Evaluator).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return (await ListAsync(specification, cancellationToken).ConfigureAwait(false)).SingleOrDefault();
    }

    /// <inheritdoc />
    public virtual async Task<TResult?> SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default)
    {
        if (specification.ResultPostProcessor is null)
            return await Source.WithSpecification(specification, Evaluator).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return (await ListAsync(specification, cancellationToken).ConfigureAwait(false)).SingleOrDefault();
    }

    /// <inheritdoc />
    public virtual Task<List<T>> ListAsync(CancellationToken cancellationToken = default) =>
        Source.ToListAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<List<T>> ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Source.ToListAsync(specification, cancellationToken, Evaluator);

    /// <inheritdoc />
    public virtual Task<List<TResult>> ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Source.ToListAsync(specification, cancellationToken, Evaluator);

    /// <inheritdoc />
    public virtual Task<PagedResult<T>> PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Source.ToPagedResultAsync(specification, cancellationToken, Evaluator);

    /// <inheritdoc />
    public virtual Task<PagedResult<TResult>> PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) =>
        Source.ToPagedResultAsync(specification, cancellationToken, Evaluator);

    /// <inheritdoc />
    public virtual Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Source.CountAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Source.CountAsync(specification, cancellationToken, Evaluator);

    /// <inheritdoc />
    public virtual Task<bool> AnyAsync(CancellationToken cancellationToken = default) =>
        Source.AnyAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<bool> AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) =>
        Source.AnyAsync(specification, cancellationToken, Evaluator);

    /// <inheritdoc />
    public virtual IAsyncEnumerable<T> AsAsyncEnumerable(QuerySpecification<T> specification) =>
        specification.PostProcessor is null
            ? Source.WithSpecification(specification, Evaluator).AsAsyncEnumerable()
            : PostProcessed(specification);

    /// <inheritdoc />
    public virtual async Task<T> AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        Context.Set<T>().Add(entity);
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return entity;
    }

    /// <inheritdoc />
    public virtual async Task<IReadOnlyList<T>> AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        List<T> added = [.. entities];

        Context.Set<T>().AddRange(added);
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return added;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The given entity is marked modified, and its owned entities are written where they differ from the
    /// database. Related entities are not saved; a reference moved to another row updates the foreign key only.
    /// A foreign key changed while its navigation still points to the stored row is saved as changed; when both
    /// were changed, to different rows, an <see cref="InvalidOperationException"/> is thrown. A foreign key whose
    /// every part is at its default value (<c>0</c>, <see langword="null"/>) may never have been set, so when the
    /// navigation points to another row than the stored one, the navigation is saved instead of refused; when the
    /// navigation still points to the stored row, the key is saved if it is <see langword="null"/> on an optional
    /// reference or is the key of an existing principal row, and the navigation is kept otherwise. This holds when the
    /// context already tracks that principal, and the foreign keys of dependents it tracks are left as they are.
    /// A navigation whose foreign key was kept is not taken as changed by a later update of the same instance until it
    /// points to another instance, and a navigation left <see langword="null"/> does not override a foreign key that
    /// is set, even when a tracked principal still lists the entity.
    /// An owned collection whose key is a shadow property is left as stored, because a detached item does not carry it.
    /// An owned reference set to <see langword="null"/> is removed from the database with the owned entities stored
    /// beneath it, except the items of an owned collection whose key is a shadow property, which are left as stored.
    /// An owned entity whose key is the key of another item, stored or tracked, is refused with a
    /// <see cref="DbUpdateException"/>. An update that fails before it reaches the database leaves the entity in the
    /// context as it was.
    /// </remarks>
    public virtual async Task<int> UpdateAsync(T entity, CancellationToken cancellationToken = default)
    {
        await new EntityUpdate<T>(Context, entity).ApplyAsync(cancellationToken).ConfigureAwait(false);
        return await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The given entities are marked modified, and their owned entities are written where they differ from the
    /// database. Related entities are not saved; a reference moved to another row updates the foreign key only.
    /// A foreign key changed while its navigation still points to the stored row is saved as changed; when both
    /// were changed, to different rows, an <see cref="InvalidOperationException"/> is thrown. A foreign key whose
    /// every part is at its default value (<c>0</c>, <see langword="null"/>) may never have been set, so when the
    /// navigation points to another row than the stored one, the navigation is saved instead of refused; when the
    /// navigation still points to the stored row, the key is saved if it is <see langword="null"/> on an optional
    /// reference or is the key of an existing principal row, and the navigation is kept otherwise. This holds when the
    /// context already tracks that principal, and the foreign keys of dependents it tracks are left as they are.
    /// A navigation whose foreign key was kept is not taken as changed by a later update of the same instance until it
    /// points to another instance, and a navigation left <see langword="null"/> does not override a foreign key that
    /// is set, even when a tracked principal still lists the entity.
    /// An owned collection whose key is a shadow property is left as stored, because a detached item does not carry it.
    /// An owned reference set to <see langword="null"/> is removed from the database with the owned entities stored
    /// beneath it, except the items of an owned collection whose key is a shadow property, which are left as stored.
    /// An owned entity whose key is the key of another item, stored or tracked, is refused with a
    /// <see cref="DbUpdateException"/>. An entity whose update fails before it reaches the database is left in the
    /// context as it was.
    /// </remarks>
    public virtual async Task<int> UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        foreach (T entity in entities)
        {
            await new EntityUpdate<T>(Context, entity).ApplyAsync(cancellationToken).ConfigureAwait(false);
        }

        return await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A detached entity is tracked with what deleting it reaches: its owned entities, the dependents it lists that
    /// still point to it, and the links of its many-to-many navigations. Its principals are not attached, and a dependent
    /// it lists whose foreign key names another row is left alone. The foreign keys of entities the context tracks are
    /// not changed. Once deleted, the entity is removed from the navigations of the principals it points to.
    /// </remarks>
    public virtual Task<int> DeleteAsync(T entity, CancellationToken cancellationToken = default)
    {
        EntityRemoval.Remove(Context, [entity]);
        return SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Each entity is deleted as <see cref="DeleteAsync"/> deletes it, in one save. The detached entities are all
    /// tracked before any is deleted, with one scan of the change tracker for the whole range.
    /// </remarks>
    public virtual Task<int> DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        EntityRemoval.Remove(Context, entities);
        return SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Removes every entity that matches the specification and returns how many were removed.
    /// </summary>
    /// <remarks>
    /// On a relational database this is a single <c>DELETE</c> that loads nothing and bypasses the
    /// change tracker. On other providers the matching entities are loaded and removed one by one.
    /// </remarks>
    public virtual async Task<int> DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default)
    {
        if (Context.Database.IsRelational())
            return await Source.ExecuteDeleteAsync(specification, cancellationToken, Evaluator).ConfigureAwait(false);

        List<T> matching = await Evaluator.Evaluate(Source, specification, criteriaOnly: true).ToListAsync(cancellationToken).ConfigureAwait(false);

        Context.Set<T>().RemoveRange(matching);
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return matching.Count;
    }

    /// <inheritdoc />
    public virtual Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        Context.SaveChangesAsync(cancellationToken);

    // A post-processor works on the whole result, so it cannot stream: the list is loaded first.
    private async IAsyncEnumerable<T> PostProcessed(
        QuerySpecification<T> specification, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (T entity in await ListAsync(specification, cancellationToken).ConfigureAwait(false))
            yield return entity;
    }
}
