using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Replaces captured variables and other member reads rooted at a constant with their current values,
/// turning <c>x => x.Age >= value(DisplayClass).min</c> into <c>x => x.Age >= 18</c>.
/// Method calls and static properties are never evaluated, so clock reads such as
/// <see cref="DateTime.Now"/> stay live.
/// </summary>
internal sealed class CapturedValueInliner : ExpressionVisitor
{
    private CapturedValueInliner()
    {
    }

    internal static Expression<Func<T, bool>> Inline<T>(Expression<Func<T, bool>> expression)
    {
        return (Expression<Func<T, bool>>)new CapturedValueInliner().Visit(expression);
    }

    // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node) =>
        StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

    protected override Expression VisitMember(MemberExpression node)
    {
        Expression? inner = Visit(node.Expression);

        if (inner is null)
        {
            // Static: only fields that cannot change are safe to freeze.
            if (node.Member is FieldInfo staticField && (staticField.IsInitOnly || staticField.IsLiteral)
                && TryRead(staticField, null, out object? staticValue))
                return Expression.Constant(staticValue, node.Type);

            return node;
        }

        if (inner is ConstantExpression { Value: object instance }
            && TryRead(node.Member, instance, out object? value))
            return Expression.Constant(value, node.Type);

        return node.Update(inner);
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        Expression operand = Visit(node.Operand);

        bool isConversion = node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked;
        if (isConversion && node.Method is null && operand is ConstantExpression constant
            && TryConvert(constant.Value, node.Type, out object? converted))
            return Expression.Constant(converted, node.Type);

        return node.Update(operand);
    }

    // new DateTime(2024, 1, 1) and friends are values written as constructor calls.
    protected override Expression VisitNew(NewExpression node)
    {
        NewExpression visited = (NewExpression)base.VisitNew(node);

        if (visited.Constructor is null || !IsImmutableValue(visited.Type))
            return visited;

        object?[] arguments = new object?[visited.Arguments.Count];
        for (int i = 0; i < arguments.Length; i++)
        {
            if (visited.Arguments[i] is not ConstantExpression argument)
                return visited;

            arguments[i] = argument.Value;
        }

        try
        {
            return Expression.Constant(visited.Constructor.Invoke(arguments), visited.Type);
        }
        catch (Exception)
        {
            // Invalid arguments: leave the call in place so it fails where it always did.
            return visited;
        }
    }

    private static bool IsImmutableValue(Type type)
    {
        return type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly)
            || type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(Guid) || type == typeof(decimal);
    }

    private static bool TryRead(MemberInfo member, object? instance, out object? value)
    {
        value = null;

        try
        {
            switch (member)
            {
                case FieldInfo field:
                    value = field.GetValue(instance);
                    return true;

                case PropertyInfo property when property.GetIndexParameters() is [] && property.CanRead:
                    value = property.GetValue(instance);
                    return true;

                default:
                    return false;
            }
        }
        catch (Exception)
        {
            // A throwing getter is left in the tree so it throws where it always did: at evaluation.
            return false;
        }
    }

    private static bool TryConvert(object? value, Type targetType, out object? converted)
    {
        converted = null;
        Type? underlying = Nullable.GetUnderlyingType(targetType);
        Type target = underlying ?? targetType;

        if (value is null)
            return !targetType.IsValueType || underlying is not null;

        if (target.IsInstanceOfType(value))
        {
            converted = value;
            return true;
        }

        try
        {
            if (target.IsEnum && IsIntegral(value.GetType()))
            {
                converted = Enum.ToObject(target, value);
                return true;
            }

            Type source = value.GetType();
            bool sourceIsIntegral = IsIntegral(source) || source.IsEnum;
            bool sourceIsFractional = IsFractional(source);
            bool targetIsNumeric = IsIntegral(target) || IsFractional(target);

            // Fractional to integral is excluded: Convert rounds where a cast truncates.
            if (targetIsNumeric && (sourceIsIntegral || (sourceIsFractional && IsFractional(target))))
            {
                converted = Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
                return true;
            }
        }
        catch (Exception)
        {
            // Overflow and friends: keep the Convert node and let the runtime decide.
        }

        return false;
    }

    private static bool IsIntegral(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.SByte or TypeCode.Byte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32
            or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Char => !type.IsEnum,
        _ => false
    };

    private static bool IsFractional(Type type)
    {
        return Type.GetTypeCode(type) is TypeCode.Single or TypeCode.Double or TypeCode.Decimal;
    }
}
