namespace Masterly.Specification;

/// <summary>
/// Represents the specification which indicates the semantics opposite to the given specification.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class NotSpecification<T> : Specification<T>, IExpressionOperator<T>
{
    private readonly ISpecification<T> _specification;

    /// <summary>
    /// Initializes a new instance of <see cref="NotSpecification{T}"/> class.
    /// </summary>
    /// <param name="specification">The specification to be reversed.</param>
    public NotSpecification(ISpecification<T> specification)
    {
        _specification = specification ?? throw new ArgumentNullException(nameof(specification));
    }

    /// <summary>
    /// Gets the specification being negated.
    /// </summary>
    public ISpecification<T> Inner => _specification;

    /// <summary>
    /// Gets the LINQ expression which represents the current specification.
    /// </summary>
    /// <returns>The LINQ expression.</returns>
    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Not;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Inner];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        return operands[0].Negate();
    }
}
