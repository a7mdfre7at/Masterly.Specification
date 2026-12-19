namespace Masterly.Specification;

/// <summary>
/// Extension methods for simplifying and structurally comparing specifications.
/// </summary>
public static class SpecificationSimplificationExtensions
{
    /// <summary>
    /// Returns an equivalent specification with a simpler expression: captured variables are replaced
    /// by their current values, constant branches are folded away, duplicate and absorbed conditions
    /// are removed, and negated comparisons are rewritten (<c>!(Age &lt; 18)</c> becomes <c>Age &gt;= 18</c>).
    /// </summary>
    /// <remarks>
    /// Captured values are read once, when this method is called. Conditions are assumed to have no
    /// side effects.
    /// </remarks>
    public static ISpecification<T> Simplify<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return new ExpressionSpecification<T>(ExpressionSimplifier.Simplify(specification.ToExpression()));
    }

    /// <summary>
    /// Determines whether two specifications produce the same expression tree, ignoring parameter names
    /// and comparing captured variables by their current values.
    /// </summary>
    public static bool IsStructurallyEqualTo<T>(this ISpecification<T> specification, ISpecification<T>? other)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return SpecificationEqualityComparer<T>.Instance.Equals(specification, other);
    }
}
