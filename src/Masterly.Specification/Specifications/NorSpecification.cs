namespace Masterly.Specification;

/// <summary>
/// Represents NOR (NOT OR) - true only when both are false.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class NorSpecification<T>(ISpecification<T> left, ISpecification<T> right) : CompositeSpecification<T>(left, right), IExpressionOperator<T>
{
    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Nor;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Left, Right];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        return operands[0].Compose(operands[1], Expression.OrElse, rebindFirst).Negate();
    }
}
