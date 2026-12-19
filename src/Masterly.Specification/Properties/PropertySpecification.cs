using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Property-based specification with type-safe comparisons.
/// </summary>
public class PropertySpecification<T, TProperty>
{
    private readonly Expression<Func<T, TProperty>> _propertySelector;

    public PropertySpecification(Expression<Func<T, TProperty>> propertySelector)
    {
        _propertySelector = propertySelector ?? throw new ArgumentNullException(nameof(propertySelector));
    }

    /// <summary>
    /// The selector the builder was created with; read by the type-specific extension classes.
    /// </summary>
    internal Expression<Func<T, TProperty>> Selector => _propertySelector;

    // A non-nullable value type can never be null, and Expression.Constant(null, type) would throw for it.
    private static bool CanBeNull => !typeof(TProperty).IsValueType || Nullable.GetUnderlyingType(typeof(TProperty)) is not null;

    /// <summary>
    /// Creates a specification where the property equals the specified value.
    /// </summary>
    public ISpecification<T> EqualTo(TProperty value)
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        BinaryExpression body = Expression.Equal(_propertySelector.Body, Expression.Constant(value, typeof(TProperty)));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the property does not equal the specified value.
    /// </summary>
    public ISpecification<T> NotEqualTo(TProperty value)
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        BinaryExpression body = Expression.NotEqual(_propertySelector.Body, Expression.Constant(value, typeof(TProperty)));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the property is null.
    /// </summary>
    /// <remarks>Never satisfied when <typeparamref name="TProperty"/> is a non-nullable value type.</remarks>
    public ISpecification<T> IsNull()
    {
        if (!CanBeNull)
            return new NoneSpecification<T>();

        ParameterExpression param = _propertySelector.Parameters[0];
        BinaryExpression body = Expression.Equal(_propertySelector.Body, Expression.Constant(null, typeof(TProperty)));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the property is not null.
    /// </summary>
    /// <remarks>Always satisfied when <typeparamref name="TProperty"/> is a non-nullable value type.</remarks>
    public ISpecification<T> IsNotNull()
    {
        if (!CanBeNull)
            return new AnySpecification<T>();

        ParameterExpression param = _propertySelector.Parameters[0];
        BinaryExpression body = Expression.NotEqual(_propertySelector.Body, Expression.Constant(null, typeof(TProperty)));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the property is in the specified collection.
    /// </summary>
    public ISpecification<T> In(params TProperty[] values) => In((IEnumerable<TProperty>)values);

    /// <summary>
    /// Creates a specification where the property is in the specified collection.
    /// </summary>
    public ISpecification<T> In(IEnumerable<TProperty> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        List<TProperty> valuesList = values.ToList();
        ParameterExpression param = _propertySelector.Parameters[0];
        MethodInfo containsMethod = typeof(Enumerable).GetMethods()
            .First(static m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(TProperty));

        MethodCallExpression body = Expression.Call(containsMethod, Expression.Constant(valuesList), _propertySelector.Body);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the property is not in the specified collection.
    /// </summary>
    public ISpecification<T> NotIn(params TProperty[] values) => In(values).Not();

    /// <summary>
    /// Creates a specification where the property is not in the specified collection.
    /// </summary>
    public ISpecification<T> NotIn(IEnumerable<TProperty> values) => In(values).Not();

    /// <summary>
    /// Creates a specification using a custom predicate on the property value.
    /// </summary>
    public ISpecification<T> Matches(Expression<Func<TProperty, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        ParameterExpression param = _propertySelector.Parameters[0];
        Expression propertyAccess = _propertySelector.Body;

        // The lambda gets a parameter of its own when the predicate declares the selector's (a predicate built from the
        // same Property builder), so no lambda in the predicate redeclares the parameter of the lambda it is nested in.
        if (ExpressionFuncExtender.DeclaresAny(predicate.Body, [param], readValues: true))
        {
            ParameterExpression own = Expression.Parameter(param.Type, param.Name);
            propertyAccess = ExpressionParameterReplacer.Replace(propertyAccess, param, own);
            param = own;
        }

        Expression predicateBody = ExpressionParameterReplacer.Replace(predicate.Body, predicate.Parameters[0], propertyAccess);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(predicateBody, param));
    }
}
