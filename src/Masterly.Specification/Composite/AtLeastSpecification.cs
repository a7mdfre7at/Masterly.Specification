namespace Masterly.Specification;

/// <summary>
/// Represents a specification where AT LEAST N of the given specifications must be satisfied.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class AtLeastSpecification<T> : Specification<T>, ISpecificationOperator<T>
{
    private readonly List<ISpecification<T>> _specifications;
    private readonly int _count;
    private readonly bool _evaluatesOperands;

    public AtLeastSpecification(int count, params ISpecification<T>[] specifications)
        : this(count, (IEnumerable<ISpecification<T>>)specifications)
    {
    }

    public AtLeastSpecification(int count, IEnumerable<ISpecification<T>> specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);

        _specifications = [.. specifications];
        _count = count;
        _evaluatesOperands = LibrarySpecification.EvaluatesOperandsOf(this);

        if (_specifications.Count == 0)
            throw new ArgumentException("At least one specification is required.", nameof(specifications));

        if (count < 0 || count > _specifications.Count)
            throw new ArgumentOutOfRangeException(nameof(count), $"Count must be between 0 and {_specifications.Count}.");
    }

    /// <summary>The smallest number of specifications that must be satisfied.</summary>
    public int Count => _count;
    /// <summary>The specifications being combined, in the order they were given.</summary>
    public IReadOnlyList<ISpecification<T>> Specifications => _specifications;

    /// <remarks>
    /// Each child is evaluated through its own <see cref="ISpecification{T}.IsSatisfiedBy"/>, so a child
    /// whose expression changes over time is always read in its current form.
    /// </remarks>
    public override bool IsSatisfiedBy(T obj)
    {
        // A subclass that overrides ToExpression() alone is evaluated as that says.
        if (!_evaluatesOperands)
            return base.IsSatisfiedBy(obj);

        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(static s => s.specification.IsSatisfiedBy(s.obj), (specification: this, obj));

        return SatisfiedCount.Of(_specifications, obj) >= _count;
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        // A child may be a count composite of its own, nested to any depth.
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(static s => s.ToExpression(), this);

        return SatisfiedCount.ToExpression(_specifications, _count, Expression.GreaterThanOrEqual);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.AtLeast;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => _specifications;

    int? ISpecificationOperator<T>.Count => _count;
}
