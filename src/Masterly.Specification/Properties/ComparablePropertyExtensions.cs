using System.Reflection;
using SelectorParts = (System.Linq.Expressions.ParameterExpression Parameter, System.Linq.Expressions.Expression PropertyAccess);

namespace Masterly.Specification;

/// <summary>
/// Extensions for comparable property specifications.
/// </summary>
public static class ComparablePropertyExtensions
{
    /// <summary>
    /// Creates a specification where the property is greater than the specified value.
    /// </summary>
    public static ISpecification<T> GreaterThan<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty value)
        where TProperty : IComparable<TProperty>?
    {
        return CreateComparisonSpec(property, value, Expression.GreaterThan);
    }

    /// <summary>
    /// Creates a specification where the property is greater than or equal to the specified value.
    /// </summary>
    public static ISpecification<T> GreaterThanOrEqual<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty value)
        where TProperty : IComparable<TProperty>?
    {
        return CreateComparisonSpec(property, value, Expression.GreaterThanOrEqual);
    }

    /// <summary>
    /// Creates a specification where the property is less than the specified value.
    /// </summary>
    public static ISpecification<T> LessThan<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty value)
        where TProperty : IComparable<TProperty>?
    {
        return CreateComparisonSpec(property, value, Expression.LessThan);
    }

    /// <summary>
    /// Creates a specification where the property is less than or equal to the specified value.
    /// </summary>
    public static ISpecification<T> LessThanOrEqual<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty value)
        where TProperty : IComparable<TProperty>?
    {
        return CreateComparisonSpec(property, value, Expression.LessThanOrEqual);
    }

    /// <summary>
    /// Creates a specification where the property is within the specified range (inclusive).
    /// </summary>
    public static ISpecification<T> InRange<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty min, TProperty max)
        where TProperty : IComparable<TProperty>?
    {
        return property.GreaterThanOrEqual(min).And(property.LessThanOrEqual(max));
    }

    /// <summary>
    /// Creates a specification where the property is within the specified exclusive range.
    /// </summary>
    public static ISpecification<T> InRangeExclusive<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty min, TProperty max)
        where TProperty : IComparable<TProperty>?
    {
        return property.GreaterThan(min).And(property.LessThan(max));
    }

    /// <summary>
    /// Creates a specification where the property is outside the specified range.
    /// </summary>
    public static ISpecification<T> OutsideRange<T, TProperty>(
        this PropertySpecification<T, TProperty> property, TProperty min, TProperty max)
        where TProperty : IComparable<TProperty>?
    {
        return property.LessThan(min).Or(property.GreaterThan(max));
    }

    private static ISpecification<T> CreateComparisonSpec<T, TProperty>(
        PropertySpecification<T, TProperty> property,
        TProperty value,
        Func<Expression, Expression, BinaryExpression> comparison)
        where TProperty : IComparable<TProperty>?
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        ConstantExpression constant = Expression.Constant(value, typeof(TProperty));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(Compare(propInfo.PropertyAccess, constant, comparison), param));
    }

    // Numeric types, DateTime, decimal and others define <, >, <= and >=. Types that only implement
    // IComparable<T>, string among them, are compared through a call whose result is set against zero.
    // A null string never satisfies such a comparison, as in SQL, where comparing with NULL is not true.
    private static BinaryExpression Compare(Expression left, Expression right, Func<Expression, Expression, BinaryExpression> comparison)
    {
        try
        {
            return comparison(left, right);
        }
        catch (InvalidOperationException)
        {
            BinaryExpression compared = comparison(CompareCall(left, right), Expression.Constant(0));
            return left.Type == typeof(string)
                ? Expression.AndAlso(Expression.NotEqual(left, Expression.Constant(null, left.Type)), compared)
                : compared;
        }
    }

    // string.Compare(a, b) and a.CompareTo(b) are what query providers translate; Comparer<T>.Default
    // handles a null receiver for other reference types when evaluated in memory.
    private static MethodCallExpression CompareCall(Expression left, Expression right)
    {
        if (left.Type == typeof(string))
            return Expression.Call(StringCompareMethod, left, right);

        if (left.Type.IsValueType)
        {
            MethodInfo? compareTo = left.Type.GetMethod(nameof(IComparable<>.CompareTo), [left.Type]);
            if (compareTo is not null)
                return Expression.Call(left, compareTo, right);

            // Implemented explicitly: call it through the interface.
            Type comparable = typeof(IComparable<>).MakeGenericType(left.Type);
            return Expression.Call(Expression.Convert(left, comparable), comparable.GetMethod(nameof(IComparable<>.CompareTo))!, right);
        }

        Type comparerType = typeof(Comparer<>).MakeGenericType(left.Type);
        object comparer = comparerType.GetProperty(nameof(Comparer<>.Default))!.GetValue(null)!;
        return Expression.Call(Expression.Constant(comparer, comparerType), comparerType.GetMethod(nameof(Comparer<>.Compare), [left.Type, left.Type])!, left, right);
    }

    private static readonly MethodInfo StringCompareMethod =
        typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

    private static SelectorParts GetPropertyInfo<T, TProperty>(
        PropertySpecification<T, TProperty> property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return (property.Selector.Parameters[0], property.Selector.Body);
    }
}
