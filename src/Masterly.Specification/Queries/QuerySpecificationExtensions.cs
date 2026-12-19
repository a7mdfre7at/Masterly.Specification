namespace Masterly.Specification;

/// <summary>
/// Extension members for applying query specifications.
/// </summary>
public static class QuerySpecificationExtensions
{
    extension<T>(IQueryable<T> source)
    {
        /// <summary>
        /// Applies a query specification's filter, searches, ordering and paging to this query.
        /// </summary>
        public IQueryable<T> Apply(QuerySpecification<T> specification)
        {
            ArgumentNullException.ThrowIfNull(specification);

            return specification.Apply(source);
        }

        /// <summary>
        /// Applies a query specification's filter, searches, ordering, paging and projection to this query.
        /// </summary>
        public IQueryable<TResult> Apply<TResult>(QuerySpecification<T, TResult> specification)
        {
            ArgumentNullException.ThrowIfNull(specification);

            return specification.Apply(source);
        }

        /// <summary>
        /// Gets this query with a query specification applied: <c>customers[activeFirstPage]</c>.
        /// </summary>
        public IQueryable<T> this[QuerySpecification<T> specification] => source.Apply(specification);
    }
}
