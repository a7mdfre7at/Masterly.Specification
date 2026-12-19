using System.Reflection;
using SelectorParts = (System.Linq.Expressions.ParameterExpression Parameter, System.Linq.Expressions.Expression PropertyAccess);

namespace Masterly.Specification;

/// <summary>
/// Extensions for string property specifications.
/// </summary>
public static class StringPropertyExtensions
{
    private static readonly MethodInfo StartsWithMethod = StringMethod(nameof(string.StartsWith), typeof(string));
    private static readonly MethodInfo EndsWithMethod = StringMethod(nameof(string.EndsWith), typeof(string));
    private static readonly MethodInfo ContainsMethod = StringMethod(nameof(string.Contains), typeof(string));
    private static readonly MethodInfo ToLowerMethod = StringMethod(nameof(string.ToLower));
    private static readonly MethodInfo IsNullOrEmptyMethod = StringMethod(nameof(string.IsNullOrEmpty), typeof(string));
    private static readonly MethodInfo IsNullOrWhiteSpaceMethod = StringMethod(nameof(string.IsNullOrWhiteSpace), typeof(string));

    /// <summary>
    /// Creates a specification where the string starts with the specified value.
    /// </summary>
    public static ISpecification<T> StartsWith<T>(this PropertySpecification<T, string> property, string value)
    {
        return CreateStringMethodSpec(property, StartsWithMethod, value);
    }

    /// <summary>
    /// Creates a specification where the string ends with the specified value.
    /// </summary>
    public static ISpecification<T> EndsWith<T>(this PropertySpecification<T, string> property, string value)
    {
        return CreateStringMethodSpec(property, EndsWithMethod, value);
    }

    /// <summary>
    /// Creates a specification where the string contains the specified value.
    /// </summary>
    public static ISpecification<T> Contains<T>(this PropertySpecification<T, string> property, string value)
    {
        return CreateStringMethodSpec(property, ContainsMethod, value);
    }

    /// <summary>
    /// Creates a specification where the string equals the value (case-insensitive).
    /// </summary>
    public static ISpecification<T> EqualsIgnoreCase<T>(this PropertySpecification<T, string> property, string value)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodCallExpression toLower = Expression.Call(propInfo.PropertyAccess, ToLowerMethod);
        BinaryExpression body = Expression.Equal(toLower, Expression.Constant(value?.ToLower()));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the string contains the value (case-insensitive).
    /// </summary>
    public static ISpecification<T> ContainsIgnoreCase<T>(this PropertySpecification<T, string> property, string value)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ArgumentNullException.ThrowIfNull(value);

        ParameterExpression param = propInfo.Parameter;
        MethodCallExpression toLower = Expression.Call(propInfo.PropertyAccess, ToLowerMethod);
        MethodCallExpression body = Expression.Call(toLower, ContainsMethod, Expression.Constant(value.ToLower()));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the string is null or empty.
    /// </summary>
    public static ISpecification<T> IsNullOrEmpty<T>(this PropertySpecification<T, string> property)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodCallExpression body = Expression.Call(IsNullOrEmptyMethod, propInfo.PropertyAccess);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the string is not null or empty.
    /// </summary>
    public static ISpecification<T> IsNotNullOrEmpty<T>(this PropertySpecification<T, string> property)
    {
        return property.IsNullOrEmpty().Not();
    }

    /// <summary>
    /// Creates a specification where the string is null or whitespace.
    /// </summary>
    public static ISpecification<T> IsNullOrWhiteSpace<T>(this PropertySpecification<T, string> property)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MethodCallExpression body = Expression.Call(IsNullOrWhiteSpaceMethod, propInfo.PropertyAccess);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the string has content (not null or whitespace).
    /// </summary>
    public static ISpecification<T> HasContent<T>(this PropertySpecification<T, string> property)
    {
        return property.IsNullOrWhiteSpace().Not();
    }

    /// <summary>
    /// Creates a specification where the string length equals the specified value.
    /// </summary>
    public static ISpecification<T> HasLength<T>(this PropertySpecification<T, string> property, int length)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MemberExpression lengthProperty = Expression.Property(propInfo.PropertyAccess, nameof(string.Length));
        BinaryExpression body = Expression.Equal(lengthProperty, Expression.Constant(length));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the string length is within the specified range.
    /// </summary>
    public static ISpecification<T> HasLengthBetween<T>(this PropertySpecification<T, string> property, int min, int max)
    {
        SelectorParts propInfo = GetPropertyInfo(property);
        ParameterExpression param = propInfo.Parameter;
        MemberExpression lengthProperty = Expression.Property(propInfo.PropertyAccess, nameof(string.Length));
        BinaryExpression minCheck = Expression.GreaterThanOrEqual(lengthProperty, Expression.Constant(min));
        BinaryExpression maxCheck = Expression.LessThanOrEqual(lengthProperty, Expression.Constant(max));
        BinaryExpression body = Expression.AndAlso(minCheck, maxCheck);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    private static ISpecification<T> CreateStringMethodSpec<T>(
        PropertySpecification<T, string> property, MethodInfo method, string value)
    {
        SelectorParts propInfo = GetPropertyInfo(property);

        // string.StartsWith, EndsWith and Contains reject null, and a null constant would be typed as
        // object, which Expression.Call refuses with an unrelated message.
        ArgumentNullException.ThrowIfNull(value);

        ParameterExpression param = propInfo.Parameter;
        MethodCallExpression body = Expression.Call(propInfo.PropertyAccess, method, Expression.Constant(value));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    private static SelectorParts GetPropertyInfo<T>(
        PropertySpecification<T, string> property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return (property.Selector.Parameters[0], property.Selector.Body);
    }

    private static MethodInfo StringMethod(string name, params Type[] parameterTypes)
    {
        return typeof(string).GetMethod(name, parameterTypes)
            ?? throw new MissingMethodException(nameof(String), name);
    }
}
