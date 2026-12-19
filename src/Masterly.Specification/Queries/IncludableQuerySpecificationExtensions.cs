namespace Masterly.Specification;

/// <summary>
/// <c>ThenInclude</c> for query specifications.
/// </summary>
public static class IncludableQuerySpecificationExtensions
{
    extension<T, TPrevious>(IIncludableQuerySpecification<T, IEnumerable<TPrevious>> source)
    {
        /// <summary>
        /// Loads a navigation of each element of the collection that was included last.
        /// </summary>
        public IncludableQuerySpecification<T, TProperty> ThenInclude<TProperty>(
            Expression<Func<TPrevious, TProperty>> navigation) =>
            Continue<T, TProperty>(source.Specification, source.Navigation, navigation);
    }

    extension<T, TPrevious>(IIncludableQuerySpecification<T, TPrevious> source)
    {
        /// <summary>
        /// Loads a navigation of the reference that was included last.
        /// </summary>
        public IncludableQuerySpecification<T, TProperty> ThenInclude<TProperty>(
            Expression<Func<TPrevious, TProperty>> navigation) =>
            Continue<T, TProperty>(source.Specification, source.Navigation, navigation);
    }

    private static IncludableQuerySpecification<T, TProperty> Continue<T, TProperty>(
        QuerySpecification<T> specification, ExpressionInclude include, LambdaExpression navigation)
    {
        ArgumentNullException.ThrowIfNull(navigation);

        include.Append(navigation);
        return new IncludableQuerySpecification<T, TProperty>(specification.State, include);
    }
}
