namespace Masterly.Specification;

/// <summary>
/// Represents exclusive OR - exactly one of the specifications must be satisfied.
/// </summary>
/// <remarks>
/// The expression is <c>(A &amp;&amp; !B) || (!A &amp;&amp; B)</c> while both operands are small, which filter rules
/// and the display features can read. Past that it is <c>(A ? 1 : 0) != (B ? 1 : 0)</c>, which holds each operand once:
/// the expanded form doubles the tree per term, so a long Xor chain would take exponential time to build, compile or
/// translate. The operands are compared as numbers because a query provider can give a plain <c>A != B</c> null
/// semantics, which would select rows where a comparison on a null column made an operand unknown.
/// </remarks>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class XorSpecification<T>(ISpecification<T> left, ISpecification<T> right) : CompositeSpecification<T>(left, right), IExpressionOperator<T>
{
    // Operands up to this many nodes are repeated in the expanded form; a chain stops expanding after a few terms.
    private const int ExpandedOperandLimit = 256;

    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Xor;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Left, Right];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        Expression<Func<T, bool>> leftExpr = operands[0];
        Expression<Func<T, bool>> rightExpr = operands[1];

        if (!IsSmall(leftExpr.Body) || !IsSmall(rightExpr.Body))
        {
            // Composing with AndAlso only shares the parameters; its two operands are then compared as 1 or 0, never null.
            Expression<Func<T, bool>> both = leftExpr.Compose(rightExpr, Expression.AndAlso, rebindFirst);
            BinaryExpression pair = (BinaryExpression)both.Body;
            ConstantExpression one = Expression.Constant(1);
            ConstantExpression zero = Expression.Constant(0);
            return Expression.Lambda<Func<T, bool>>(
                Expression.NotEqual(Expression.Condition(pair.Left, one, zero), Expression.Condition(pair.Right, one, zero)),
                both.Parameters);
        }

        // XOR: (A && !B) || (!A && B)
        Expression<Func<T, bool>> leftTrue = leftExpr;
        Expression<Func<T, bool>> rightTrue = rightExpr;
        Expression<Func<T, bool>> leftFalse = leftExpr.Negate();
        Expression<Func<T, bool>> rightFalse = rightExpr.Negate();

        return leftTrue.And(rightFalse).Or(leftFalse.And(rightTrue));
    }

    internal static bool IsSmall(Expression body)
    {
        NodeCounter counter = new();
        counter.Visit(body);
        return counter.Count <= ExpandedOperandLimit;
    }

    // Counts nodes as a tree walk sees them, and stops just past the limit.
    private sealed class NodeCounter : ExpressionVisitor
    {
        public int Count { get; private set; }

        public override Expression? Visit(Expression? node) => Count++ > ExpandedOperandLimit ? node : base.Visit(node);
    }
}
