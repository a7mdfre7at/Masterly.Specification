namespace Masterly.Specification;

/// <summary>
/// Represents bi-conditional (A if and only if B).
/// Both must be true or both must be false.
/// </summary>
/// <remarks>
/// The expression is <c>(A &amp;&amp; B) || (!A &amp;&amp; !B)</c> while both operands are small. Past that it is
/// <c>(A ? 1 : 0) == (B ? 1 : 0)</c>, which holds each operand once, for the reasons given on <see cref="XorSpecification{T}"/>.
/// </remarks>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class IffSpecification<T>(ISpecification<T> left, ISpecification<T> right) : CompositeSpecification<T>(left, right), IExpressionOperator<T>
{
    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Iff;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Left, Right];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        Expression<Func<T, bool>> leftExpr = operands[0];
        Expression<Func<T, bool>> rightExpr = operands[1];

        if (!XorSpecification<T>.IsSmall(leftExpr.Body) || !XorSpecification<T>.IsSmall(rightExpr.Body))
        {
            Expression<Func<T, bool>> both = leftExpr.Compose(rightExpr, Expression.AndAlso, rebindFirst);
            BinaryExpression pair = (BinaryExpression)both.Body;
            ConstantExpression one = Expression.Constant(1);
            ConstantExpression zero = Expression.Constant(0);
            return Expression.Lambda<Func<T, bool>>(
                Expression.Equal(Expression.Condition(pair.Left, one, zero), Expression.Condition(pair.Right, one, zero)),
                both.Parameters);
        }

        // IFF: (A && B) || (!A && !B)
        Expression<Func<T, bool>> notLeft = leftExpr.Negate();
        Expression<Func<T, bool>> notRight = rightExpr.Negate();

        return leftExpr.And(rightExpr).Or(notLeft.And(notRight));
    }
}
