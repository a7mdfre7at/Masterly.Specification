namespace Masterly.Specification;

/// <summary>
/// Represents NAND (NOT AND) - false only when both are true.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class NandSpecification<T>(ISpecification<T> left, ISpecification<T> right) : CompositeSpecification<T>(left, right), IExpressionOperator<T>
{
    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Nand;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Left, Right];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        return operands[0].Compose(operands[1], Expression.AndAlso, rebindFirst).Negate();
    }
}
