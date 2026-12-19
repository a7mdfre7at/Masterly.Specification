using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Recognises the member paths a counterfactual can change: chains of properties and fields read from
/// the parameter, such as <c>x.Address.City</c>. A chain stops at the first member a framework type
/// declares, so <c>x.Name.Length</c> is the path <c>Name</c> and <c>x.Score.Value</c> is <c>Score</c>.
/// </summary>
internal static class CounterfactualMembers
{
    internal static Expression Strip(Expression expression)
    {
        while (true)
        {
            switch (expression)
            {
                case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion:
                    expression = conversion.Operand;
                    continue;
                case MemberExpression { Member.Name: nameof(Nullable<>.Value), Expression: { } inner }
                    when Nullable.GetUnderlyingType(inner.Type) is not null:
                    expression = inner;
                    continue;
                default:
                    return expression;
            }
        }
    }

    internal static bool TryGetPath(
        Expression expression,
        ParameterExpression root,
        [NotNullWhen(true)] out string? key,
        [NotNullWhen(true)] out MemberInfo[]? members)
    {
        key = null;
        members = null;

        List<MemberInfo> chain = [];
        Expression? current = expression;

        while (current is MemberExpression member)
        {
            if (member.Member is not (PropertyInfo or FieldInfo) || IsFrameworkMember(member.Member))
                return false;

            chain.Insert(0, member.Member);
            current = member.Expression;
        }

        if (chain.Count == 0 || current is null || Strip(current) != root)
            return false;

        members = [.. chain];
        key = string.Join(".", chain.Select(static m => m.Name));
        return true;
    }

    internal static string KeyOf(LambdaExpression selector, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(selector, parameterName);

        if (TryGetPath(Strip(selector.Body), selector.Parameters[0], out string? key, out _))
            return key;

        throw new ArgumentException(
            "The selector must read a property or field of the parameter, such as c => c.Address.City.", parameterName);
    }

    internal static object? Read(MemberInfo[] members, object? root)
    {
        object? value = root;

        try
        {
            foreach (MemberInfo member in members)
            {
                if (value is null)
                    return null;

                value = member is PropertyInfo property ? property.GetValue(value) : ((FieldInfo)member).GetValue(value);
            }

            return value;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool IsFrameworkMember(MemberInfo member)
    {
        string? ns = member.DeclaringType?.Namespace;
        return ns is not null && (ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal));
    }
}
