namespace Masterly.Specification;

/// <summary>
/// Represents a specification where ANY of the given specifications must be satisfied.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class AnyOfSpecification<T> : Specification<T>, ISpecificationOperator<T>
{
    private readonly List<ISpecification<T>> _specifications;

    public AnyOfSpecification(params ISpecification<T>[] specifications)
        : this((IEnumerable<ISpecification<T>>)specifications)
    {
    }

    public AnyOfSpecification(IEnumerable<ISpecification<T>> specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);

        _specifications = [.. specifications];

        if (_specifications.Count == 0)
            throw new ArgumentException("At least one specification is required.", nameof(specifications));
    }

    /// <summary>The specifications being combined, in the order they were given.</summary>
    public IReadOnlyList<ISpecification<T>> Specifications => _specifications;

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Or;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => _specifications;

    bool ISpecificationOperator<T>.IsAssociative => true;

    public override Expression<Func<T, bool>> ToExpression() => Combine(0, _specifications.Count);

    // Joins the operands as a balanced tree rather than a left-deep chain, so a long list stays shallow
    // enough for the expression compiler, whose emit recursion has no stack guard.
    private Expression<Func<T, bool>> Combine(int start, int count)
    {
        if (count == 1)
            return _specifications[start].ToExpression();

        int half = count / 2;
        return Combine(start, count - half).Or(Combine(start + count - half, half));
    }
}
