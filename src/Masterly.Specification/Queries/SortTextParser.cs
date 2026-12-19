using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Turns sort text such as <c>"Name desc, Address.City"</c> into sort operations.
/// </summary>
internal static class SortTextParser
{
    private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;

    public static List<SortOperation<T>> Parse<T>(string ordering, ReadOnlySpan<string> allowedFields)
    {
        List<SortOperation<T>> operations = [];

        foreach (string key in ordering.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            (string field, bool descending) = key.Split(' ', StringSplitOptions.RemoveEmptyEntries) switch
            {
                [string name] => (name, false),
                [string name, string direction] when IsAscending(direction) => (name, false),
                [string name, string direction] when IsDescending(direction) => (name, true),
                _ => throw new ArgumentException(
                    $"'{key}' is not a valid sort key. Expected a member name, optionally followed by 'asc' or 'desc'.",
                    nameof(ordering))
            };

            if (!allowedFields.IsEmpty && !IsAllowed(field, allowedFields))
                throw new ArgumentException($"Sorting by '{field}' is not allowed.", nameof(ordering));

            operations.Add(SortOperation<T>.Create(BuildSelector<T>(field, ordering), descending));
        }

        if (operations.Count == 0)
            throw new ArgumentException("The ordering does not name any member to sort by.", nameof(ordering));

        return operations;
    }

    private static bool IsAscending(string direction) =>
        direction.Equals("asc", StringComparison.OrdinalIgnoreCase) || direction.Equals("ascending", StringComparison.OrdinalIgnoreCase);

    private static bool IsDescending(string direction) =>
        direction.Equals("desc", StringComparison.OrdinalIgnoreCase) || direction.Equals("descending", StringComparison.OrdinalIgnoreCase);

    private static bool IsAllowed(string field, ReadOnlySpan<string> allowedFields)
    {
        foreach (string allowed in allowedFields)
        {
            if (allowed.Equals(field, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static LambdaExpression BuildSelector<T>(string path, string ordering)
    {
        ParameterExpression parameter = Expression.Parameter(typeof(T), "x");
        Expression body = parameter;

        foreach (string segment in path.Split('.'))
        {
            MemberInfo member = FindMember(body.Type, segment)
                ?? throw new ArgumentException($"'{segment}' is not a public property or field of {body.Type.Name}.", nameof(ordering));

            body = Expression.MakeMemberAccess(body, member);
        }

        return Expression.Lambda(body, parameter);
    }

    private static MemberInfo? FindMember(Type type, string name)
    {
        try
        {
            return (MemberInfo?)type.GetProperty(name, PublicInstance) ?? type.GetField(name, PublicInstance);
        }
        catch (AmbiguousMatchException)
        {
            // Two members differ only by case: fall back to the exact spelling.
            const BindingFlags exact = BindingFlags.Public | BindingFlags.Instance;
            return (MemberInfo?)type.GetProperty(name, exact) ?? type.GetField(name, exact);
        }
    }
}
