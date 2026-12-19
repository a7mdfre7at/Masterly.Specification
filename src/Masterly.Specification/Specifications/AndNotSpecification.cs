namespace Masterly.Specification;

/// <summary>
/// Represents the combined specification which indicates that the first specification
/// can be satisifed by the given object whereas the second one cannot.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class AndNotSpecification<T> : CompositeSpecification<T>, IExpressionOperator<T>
{
    /// <summary>
    /// Constructs a new instance of <see cref="AndNotSpecification{T}"/> class.
    /// </summary>
    /// <param name="left">The first specification.</param>
    /// <param name="right">The second specification.</param>
    public AndNotSpecification(ISpecification<T> left, ISpecification<T> right) : base(left, right)
    {
    }

    /// <summary>
    /// Gets the LINQ expression which represents the current specification.
    /// </summary>
    /// <returns>The LINQ expression.</returns>
    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.AndNot;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Left, Right];

    // Version 2 built them in this order.
    bool IExpressionOperator<T>.BuildsLastOperandFirst => true;

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        return operands[0].Compose(operands[1].Negate(), Expression.AndAlso, rebindFirst);
    }
}
