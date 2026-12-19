namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Applies specifications to Entity Framework Core queries and runs them.
/// </summary>
public static class SpecificationQueryableExtensions
{
    extension<T>(IQueryable<T> source)
        where T : class
    {
        /// <summary>
        /// Applies a query specification to this query: filter, search, includes, ordering,
        /// loading options and paging. The result is still a query and can be composed further.
        /// </summary>
        /// <param name="specification">The query specification to apply.</param>
        /// <param name="evaluator">The evaluator to use; <see cref="SpecificationEvaluator.Default"/> when omitted.</param>
        public IQueryable<T> WithSpecification(QuerySpecification<T> specification, QueryEvaluator? evaluator = null) =>
            (evaluator ?? SpecificationEvaluator.Default).Evaluate(source, specification);

        /// <summary>
        /// Applies a projected query specification to this query.
        /// </summary>
        public IQueryable<TResult> WithSpecification<TResult>(
            QuerySpecification<T, TResult> specification, QueryEvaluator? evaluator = null) =>
            (evaluator ?? SpecificationEvaluator.Default).Evaluate(source, specification);

        /// <summary>
        /// Filters this query by a specification.
        /// </summary>
        public IQueryable<T> WithSpecification(ISpecification<T> specification)
        {
            ArgumentNullException.ThrowIfNull(specification);

            return source.Where(specification);
        }

        /// <summary>
        /// Runs the query specification and returns the results, after its post-processing if it has any.
        /// </summary>
        public async Task<List<T>> ToListAsync(
            QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null)
        {
            List<T> items = await source.WithSpecification(specification, evaluator).ToListAsync(cancellationToken).ConfigureAwait(false);

            return specification.PostProcessor is { } processor ? [.. processor(items)] : items;
        }

        /// <summary>
        /// Runs the projected query specification and returns the results, after its post-processing if it has any.
        /// </summary>
        public async Task<List<TResult>> ToListAsync<TResult>(
            QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null)
        {
            List<TResult> items = await source.WithSpecification(specification, evaluator).ToListAsync(cancellationToken).ConfigureAwait(false);

            return specification.ResultPostProcessor is { } processor ? [.. processor(items)] : items;
        }

        /// <summary>
        /// Counts the entities that match the query specification. Ordering, paging and includes are left out of the count.
        /// </summary>
        public Task<int> CountAsync(
            QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null) =>
            source.Matching(specification, evaluator).CountAsync(cancellationToken);

        /// <summary>
        /// Returns whether any entity matches the query specification.
        /// </summary>
        public Task<bool> AnyAsync(
            QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null) =>
            source.Matching(specification, evaluator).AnyAsync(cancellationToken);

        /// <summary>
        /// Runs the query specification and a count of everything that matches it, and returns both as one page.
        /// </summary>
        public async Task<PagedResult<T>> ToPagedResultAsync(
            QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null)
        {
            int total = await source.CountAsync(specification, cancellationToken, evaluator).ConfigureAwait(false);
            List<T> rows = await source.WithSpecification(specification, evaluator).ToListAsync(cancellationToken).ConfigureAwait(false);
            List<T> items = specification.PostProcessor is { } processor ? [.. processor(rows)] : rows;

            return Page(specification, items, total, rows.Count);
        }

        /// <summary>
        /// Runs the projected query specification and a count of everything that matches it, and returns both as one page.
        /// </summary>
        public async Task<PagedResult<TResult>> ToPagedResultAsync<TResult>(
            QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null)
        {
            IQueryable<T> matching = source.Matching(specification, evaluator);

            int total = specification.ManySelector is { } many
                ? await matching.SelectMany(many).CountAsync(cancellationToken).ConfigureAwait(false)
                : await matching.CountAsync(cancellationToken).ConfigureAwait(false);

            List<TResult> rows = await source.WithSpecification(specification, evaluator).ToListAsync(cancellationToken).ConfigureAwait(false);
            List<TResult> items = specification.ResultPostProcessor is { } processor ? [.. processor(rows)] : rows;

            return Page(specification, items, total, rows.Count);
        }

        /// <summary>
        /// Deletes every entity that matches the query specification with a single command, without
        /// loading them, and returns how many were deleted. Ordering and paging are ignored.
        /// </summary>
        /// <remarks>
        /// The command runs immediately and bypasses the change tracker, so entities already loaded
        /// into a context are not updated. It needs a relational database provider.
        /// </remarks>
        public Task<int> ExecuteDeleteAsync(
            QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = null) =>
            source.Matching(specification, evaluator).ExecuteDeleteAsync(cancellationToken);

        private IQueryable<T> Matching(QuerySpecification<T> specification, QueryEvaluator? evaluator) =>
            (evaluator ?? SpecificationEvaluator.Default).Evaluate(source, specification, criteriaOnly: true);
    }

    private static PagedResult<TItem> Page<T, TItem>(QuerySpecification<T> specification, List<TItem> items, int total, int rows)
    {
        // Without a page size the whole result is one page.
        int pageSize = specification.TakeCount ?? Math.Max(items.Count, 1);
        int pageNumber = pageSize == 0 ? 1 : (specification.SkipCount ?? 0) / pageSize + 1;

        // A keyset page has no offset: one that is not full is the last page. Post-processing
        // can drop items from a full page, so the rows read decide.
        if (specification.SeekPredicate is not null && rows < pageSize)
            pageNumber = Math.Max(pageNumber, (int)Math.Ceiling(total / (double)pageSize));

        return new PagedResult<TItem>(items, total, pageNumber, pageSize);
    }
}
