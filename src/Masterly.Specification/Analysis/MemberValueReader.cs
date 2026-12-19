using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Reads the member paths a condition touches (<c>x.Address.City</c>) from an actual object.
/// </summary>
internal static class MemberValueReader
{
    internal static IReadOnlyDictionary<string, object?> Read<T>(LambdaExpression? condition, T obj)
    {
        Dictionary<string, object?> values = new();

        if (condition is not { Parameters: [ParameterExpression root, ..] })
            return values;

        PathCollector collector = new(root);
        collector.Visit(condition.Body);

        foreach (List<MemberInfo> path in collector.Paths)
        {
            string key = string.Join(".", path.Select(static m => m.Name));
            if (!values.ContainsKey(key) && TryRead(path, obj, out object? value))
                values[key] = value;
        }

        return values;
    }

    private static bool TryRead(List<MemberInfo> path, object? root, out object? value)
    {
        value = root;

        try
        {
            foreach (MemberInfo member in path)
            {
                if (value is null)
                    return true;

                value = member is PropertyInfo property ? property.GetValue(value) : ((FieldInfo)member).GetValue(value);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed class PathCollector(ParameterExpression root) : ExpressionVisitor
    {
        internal List<List<MemberInfo>> Paths { get; } = [];

        // A long condition is walked on StackGuard's large-stack thread once the caller's stack runs low; only the
        // member paths are collected there, the values are read on the caller's thread.
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

        protected override Expression VisitMember(MemberExpression node)
        {
            MemberExpression outermost = node;

            // Score.Value and Score.HasValue are reported as Score.
            while (outermost.Expression is MemberExpression parent
                && Nullable.GetUnderlyingType(parent.Type) is not null)
                outermost = parent;

            List<MemberInfo> path = [];
            Expression? current = outermost;

            while (current is MemberExpression member)
            {
                if (member.Member is not (PropertyInfo or FieldInfo))
                    return base.VisitMember(node);

                path.Insert(0, member.Member);
                current = member.Expression;
            }

            if (current != root || path.Count == 0)
                return base.VisitMember(node);

            Paths.Add(path);
            return node;
        }
    }
}
