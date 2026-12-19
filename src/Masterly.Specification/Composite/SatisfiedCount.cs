namespace Masterly.Specification;

/// <summary>
/// Counts how many of several specifications are satisfied, for the specifications that compare that count with a number.
/// </summary>
internal static class SatisfiedCount
{
    /// <summary>
    /// Counts the specifications an object satisfies, through their own <see cref="ISpecification{T}.IsSatisfiedBy"/>.
    /// </summary>
    internal static int Of<T>(List<ISpecification<T>> specifications, T obj)
    {
        int satisfied = 0;

        foreach (ISpecification<T> specification in specifications)
        {
            if (specification.IsSatisfiedBy(obj))
                satisfied++;
        }

        return satisfied;
    }

    /// <summary>
    /// Builds the same count as an expression, a sum of <c>condition ? 1 : 0</c>, and the predicate that
    /// <paramref name="compare"/> makes of it and <paramref name="count"/>.
    /// </summary>
    internal static Expression<Func<T, bool>> ToExpression<T>(List<ISpecification<T>> specifications, int count,
        Func<Expression, Expression, BinaryExpression> compare)
    {
        ParameterExpression parameter = Expression.Parameter(typeof(T), "x");
        Expression sum = Expression.Constant(0);

        foreach (ISpecification<T> specification in specifications)
        {
            Expression<Func<T, bool>> expression = specification.ToExpression();
            Expression condition = ExpressionParameterReplacer.Replace(expression.Body, expression.Parameters[0], parameter);
            sum = Expression.Add(sum, Expression.Condition(condition, Expression.Constant(1), Expression.Constant(0)));
        }

        return Expression.Lambda<Func<T, bool>>(compare(sum, Expression.Constant(count)), parameter);
    }
}
