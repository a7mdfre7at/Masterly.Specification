using System.Diagnostics.CodeAnalysis;

namespace Masterly.Specification;

/// <summary>
/// Rewrites comparisons into their logical opposites where that is exact.
/// </summary>
internal static class ComparisonInverter
{
    /// <summary>
    /// Produces the comparison that is true exactly when <paramref name="comparison"/> is false.
    /// Ordering comparisons are not inverted for nullable or floating-point operands, where
    /// <c>!(a &lt; b)</c> and <c>a &gt;= b</c> differ for null and NaN.
    /// </summary>
    internal static bool TryInvert(BinaryExpression comparison, [NotNullWhen(true)] out Expression? inverted)
    {
        inverted = null;

        (ExpressionType Opposite, bool IsOrdering)? inversion = comparison.NodeType switch
        {
            ExpressionType.Equal => (ExpressionType.NotEqual, false),
            ExpressionType.NotEqual => (ExpressionType.Equal, false),
            ExpressionType.LessThan => (ExpressionType.GreaterThanOrEqual, true),
            ExpressionType.LessThanOrEqual => (ExpressionType.GreaterThan, true),
            ExpressionType.GreaterThan => (ExpressionType.LessThanOrEqual, true),
            ExpressionType.GreaterThanOrEqual => (ExpressionType.LessThan, true),
            _ => null
        };

        if (inversion is not (ExpressionType opposite, bool isOrdering))
            return false;

        if (comparison.IsLiftedToNull)
            return false;

        Type operandType = comparison.Left.Type;
        if (comparison.Method is not null && !HasWellBehavedOperators(Nullable.GetUnderlyingType(operandType) ?? operandType))
            return false;

        if (isOrdering && (!HasTotalOrder(operandType) || !HasTotalOrder(comparison.Right.Type)))
            return false;

        try
        {
            inverted = Expression.MakeBinary(opposite, comparison.Left, comparison.Right);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Moves a constant on the left of a comparison to the right: <c>18 &lt;= x.Age</c> becomes <c>x.Age &gt;= 18</c>.
    /// </summary>
    internal static Expression PutConstantOnRight(Expression expression)
    {
        if (expression is not BinaryExpression { Left: ConstantExpression, Right: not ConstantExpression } comparison)
            return expression;

        ExpressionType? mirror = comparison.NodeType switch
        {
            ExpressionType.Equal or ExpressionType.NotEqual => comparison.NodeType,
            ExpressionType.LessThan => ExpressionType.GreaterThan,
            ExpressionType.LessThanOrEqual => ExpressionType.GreaterThanOrEqual,
            ExpressionType.GreaterThan => ExpressionType.LessThan,
            ExpressionType.GreaterThanOrEqual => ExpressionType.LessThanOrEqual,
            _ => null
        };

        if (mirror is not ExpressionType mirrored)
            return expression;

        try
        {
            return Expression.MakeBinary(mirrored, comparison.Right, comparison.Left);
        }
        catch (InvalidOperationException)
        {
            return expression;
        }
    }

    private static bool HasTotalOrder(Type type)
    {
        return Nullable.GetUnderlyingType(type) is null && type != typeof(float) && type != typeof(double)
            && type != typeof(Half);
    }

    private static bool HasWellBehavedOperators(Type type)
    {
        return type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime)
            || type == typeof(DateTimeOffset) || type == typeof(TimeSpan) || type == typeof(DateOnly)
            || type == typeof(TimeOnly) || type == typeof(Guid);
    }
}
