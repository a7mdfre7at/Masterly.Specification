namespace Masterly.Specification;

/// <summary>
/// Represents logical implication (A implies B = !A || B).
/// If A is true, then B must be true. If A is false, result is true regardless of B.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class ImpliesSpecification<T>(ISpecification<T> left, ISpecification<T> right) : CompositeSpecification<T>(left, right), IExpressionOperator<T>
{
    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Implies;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Left, Right];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        return operands[0].Negate().Compose(operands[1], Expression.OrElse, rebindFirst);
    }
}
