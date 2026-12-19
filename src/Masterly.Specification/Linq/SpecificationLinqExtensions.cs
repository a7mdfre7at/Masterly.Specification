namespace Masterly.Specification;

/// <summary>
/// LINQ operators that accept specifications directly, for both query providers and in-memory sequences.
/// </summary>
/// <remarks>
/// Queryable overloads pass the specification's expression to the provider. Enumerable overloads call
/// <see cref="ISpecification{T}.IsSatisfiedBy"/>, so decorators such as memoization and instrumentation
/// take part. The overloads taking <see cref="Specification{T}"/> exist so that a class-typed argument
/// binds here unambiguously instead of competing with its implicit conversion to an expression.
/// </remarks>
public static class SpecificationLinqExtensions
{
    /// <summary>
    /// Filters a query to the elements that satisfy the specification.
    /// </summary>
    public static IQueryable<T> Where<T>(this IQueryable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Where(ExpressionOf(specification));
    }

    /// <summary>
    /// Filters a query to the elements that satisfy the specification.
    /// </summary>
    public static IQueryable<T> Where<T>(this IQueryable<T> source, Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Where(ExpressionOf(specification));
    }

    /// <summary>
    /// Filters a query to the elements that do not satisfy the specification.
    /// </summary>
    public static IQueryable<T> WhereNot<T>(this IQueryable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Where(Negate(ExpressionOf(specification)));
    }

    /// <summary>
    /// Determines whether any element of a query satisfies the specification.
    /// </summary>
    public static bool Any<T>(this IQueryable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Any(ExpressionOf(specification));
    }

    /// <summary>
    /// Determines whether any element of a query satisfies the specification.
    /// </summary>
    public static bool Any<T>(this IQueryable<T> source, Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Any(ExpressionOf(specification));
    }

    /// <summary>
    /// Determines whether every element of a query satisfies the specification.
    /// </summary>
    public static bool All<T>(this IQueryable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.All(ExpressionOf(specification));
    }

    /// <summary>
    /// Determines whether every element of a query satisfies the specification.
    /// </summary>
    public static bool All<T>(this IQueryable<T> source, Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.All(ExpressionOf(specification));
    }

    /// <summary>
    /// Counts the elements of a query that satisfy the specification.
    /// </summary>
    public static int Count<T>(this IQueryable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Count(ExpressionOf(specification));
    }

    /// <summary>
    /// Counts the elements of a query that satisfy the specification.
    /// </summary>
    public static int Count<T>(this IQueryable<T> source, Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Count(ExpressionOf(specification));
    }

    /// <summary>
    /// Filters a sequence to the elements that satisfy the specification.
    /// </summary>
    public static IEnumerable<T> Where<T>(this IEnumerable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Where(PredicateOf(specification));
    }

    /// <summary>
    /// Filters a sequence to the elements that do not satisfy the specification.
    /// </summary>
    public static IEnumerable<T> WhereNot<T>(this IEnumerable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        Func<T, bool> predicate = PredicateOf(specification);
        return source.Where(item => !predicate(item));
    }

    /// <summary>
    /// Determines whether any element of a sequence satisfies the specification.
    /// </summary>
    public static bool Any<T>(this IEnumerable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Any(PredicateOf(specification));
    }

    /// <summary>
    /// Determines whether every element of a sequence satisfies the specification.
    /// </summary>
    public static bool All<T>(this IEnumerable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.All(PredicateOf(specification));
    }

    /// <summary>
    /// Counts the elements of a sequence that satisfy the specification.
    /// </summary>
    public static int Count<T>(this IEnumerable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return source.Count(PredicateOf(specification));
    }

    /// <summary>
    /// Splits a sequence in one pass into the elements that satisfy the specification and those that do not.
    /// </summary>
    public static (IReadOnlyList<T> Satisfied, IReadOnlyList<T> Unsatisfied) Partition<T>(
        this IEnumerable<T> source, ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);

        Func<T, bool> predicate = PredicateOf(specification);
        List<T> satisfied = [];
        List<T> unsatisfied = [];

        foreach (T item in source)
            (predicate(item) ? satisfied : unsatisfied).Add(item);

        return (satisfied, unsatisfied);
    }

    private static Expression<Func<T, bool>> ExpressionOf<T>(ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        // A provider is about to receive this expression; span-based collection calls written
        // in C# 14 or later are rewritten to the form every provider translates.
        return SpanCallNormalizer.Normalize(specification.ToExpression());
    }

    private static Func<T, bool> PredicateOf<T>(ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return specification.IsSatisfiedBy;
    }

    private static Expression<Func<T, bool>> Negate<T>(Expression<Func<T, bool>> expression)
    {
        return Expression.Lambda<Func<T, bool>>(Expression.Not(expression.Body), expression.Parameters);
    }
}
