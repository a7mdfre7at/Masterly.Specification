namespace Masterly.Specification;

/// <summary>
/// Compares specifications by the structure of their expressions, so that equal filters can be used
/// as dictionary keys or deduplicated.
/// </summary>
/// <typeparam name="T">The type of the object to which the specifications are applied.</typeparam>
public sealed class SpecificationEqualityComparer<T> : IEqualityComparer<ISpecification<T>>
{
    /// <summary>
    /// Gets the shared comparer instance.
    /// </summary>
    public static SpecificationEqualityComparer<T> Instance { get; } = new();

    /// <summary>Whether both specifications have structurally equal expressions, comparing constants by value.</summary>
    public bool Equals(ISpecification<T>? x, ISpecification<T>? y)
    {
        if (ReferenceEquals(x, y))
            return true;

        if (x is null || y is null)
            return false;

        return ExpressionEqualityComparer.AreEqual(
            CapturedValueInliner.Inline(x.ToExpression()),
            CapturedValueInliner.Inline(y.ToExpression()),
            true);
    }

    /// <summary>A hash code that is equal for structurally equal specifications.</summary>
    public int GetHashCode(ISpecification<T>? obj)
    {
        if (obj is null)
            return 0;

        return ExpressionEqualityComparer.GetHashCode(CapturedValueInliner.Inline(obj.ToExpression()));
    }
}
