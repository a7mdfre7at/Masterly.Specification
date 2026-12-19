using System.Reflection;
using SelectorParts = (System.Linq.Expressions.ParameterExpression Parameter, System.Linq.Expressions.Expression PropertyAccess);

namespace Masterly.Specification;

/// <summary>
/// Extensions for collection property specifications.
/// </summary>
public static class CollectionPropertyExtensions
{
    /// <summary>
    /// Creates a specification where the collection contains the specified value.
    /// </summary>
    public static ISpecification<T> Contains<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property, TElement value)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo containsMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression body = Expression.Call(containsMethod, propInfo.PropertyAccess, Expression.Constant(value, typeof(TElement)));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the collection is empty.
    /// </summary>
    public static ISpecification<T> IsEmpty<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo anyMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 1)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression anyCall = Expression.Call(anyMethod, propInfo.PropertyAccess);
        UnaryExpression body = Expression.Not(anyCall);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the collection is not empty.
    /// </summary>
    public static ISpecification<T> IsNotEmpty<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property)
    {
        return property.IsEmpty().Not();
    }

    /// <summary>
    /// Creates a specification where the collection has the exact count.
    /// </summary>
    public static ISpecification<T> HasCount<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property, int count)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo countMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Count) && m.GetParameters().Length == 1)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression countCall = Expression.Call(countMethod, propInfo.PropertyAccess);
        BinaryExpression body = Expression.Equal(countCall, Expression.Constant(count));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the collection count is at least the specified value.
    /// </summary>
    public static ISpecification<T> HasMinCount<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property, int minCount)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo countMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Count) && m.GetParameters().Length == 1)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression countCall = Expression.Call(countMethod, propInfo.PropertyAccess);
        BinaryExpression body = Expression.GreaterThanOrEqual(countCall, Expression.Constant(minCount));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the collection count is at most the specified value.
    /// </summary>
    public static ISpecification<T> HasMaxCount<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property, int maxCount)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo countMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Count) && m.GetParameters().Length == 1)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression countCall = Expression.Call(countMethod, propInfo.PropertyAccess);
        BinaryExpression body = Expression.LessThanOrEqual(countCall, Expression.Constant(maxCount));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where any element in the collection satisfies the predicate.
    /// </summary>
    public static ISpecification<T> Any<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property,
        Expression<Func<TElement, bool>> predicate)
    {
        SelectorParts propInfo = GetPropertyInfo(property, predicate);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo anyMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression body = Expression.Call(anyMethod, propInfo.PropertyAccess, predicate);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where all elements in the collection satisfy the predicate.
    /// </summary>
    public static ISpecification<T> All<T, TElement>(
        this PropertySpecification<T, IEnumerable<TElement>> property,
        Expression<Func<TElement, bool>> predicate)
    {
        SelectorParts propInfo = GetPropertyInfo(property, predicate);
        ParameterExpression param = propInfo.Parameter;
        MethodInfo allMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.All) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(TElement));

        MethodCallExpression body = Expression.Call(allMethod, propInfo.PropertyAccess, predicate);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    private static SelectorParts GetPropertyInfo<T, TElement>(
        PropertySpecification<T, IEnumerable<TElement>> property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return (property.Selector.Parameters[0], property.Selector.Body);
    }

    // The outer lambda gets a parameter of its own when the predicate declares the selector's (a predicate built from
    // the same Property builder), so the predicate never redeclares the parameter of the lambda it is nested in.
    private static SelectorParts GetPropertyInfo<T, TElement>(
        PropertySpecification<T, IEnumerable<TElement>> property, Expression<Func<TElement, bool>> predicate)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        if (!ExpressionFuncExtender.DeclaresAny(predicate, [propInfo.Parameter], readValues: true))
            return propInfo;

        ParameterExpression param = Expression.Parameter(propInfo.Parameter.Type, propInfo.Parameter.Name);
        return (param, ExpressionParameterReplacer.Replace(propInfo.PropertyAccess, propInfo.Parameter, param));
    }
}
