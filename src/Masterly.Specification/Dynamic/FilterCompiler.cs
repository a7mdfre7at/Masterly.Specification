using System.Collections;
using System.Globalization;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Turns a <see cref="FilterRule"/> into a predicate expression for a concrete type. Only public
/// properties and fields can be referenced and no user-supplied text is ever executed, so rules from
/// untrusted sources cannot reach arbitrary code.
/// </summary>
internal static class FilterCompiler
{
    /// <summary>
    /// The most segments a field path such as <c>Address.City</c> may have, which bounds the depth of
    /// the member chain built from hostile input.
    /// </summary>
    internal const int MaxPathSegments = 32;

    private static readonly MethodInfo StringContains = StringMethod(nameof(string.Contains), typeof(string));
    private static readonly MethodInfo StringStartsWith = StringMethod(nameof(string.StartsWith), typeof(string));
    private static readonly MethodInfo StringEndsWith = StringMethod(nameof(string.EndsWith), typeof(string));
    private static readonly MethodInfo StringToLower = StringMethod(nameof(string.ToLower));
    private static readonly MethodInfo StringCompare = StringMethod(nameof(string.Compare), typeof(string), typeof(string));
    internal static readonly MethodInfo ValueEquals = typeof(FilterValues).GetMethod(nameof(FilterValues.AreEqual), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo EnumerableContains = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(static m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2);

    internal static Expression<Func<T, bool>> Compile<T>(FilterRule rule, SpecificationParseOptions options)
    {
        ArgumentNullException.ThrowIfNull(rule);

        ParameterExpression parameter = Expression.Parameter(typeof(T), "x");
        return Expression.Lambda<Func<T, bool>>(Build(rule, parameter, options), parameter);
    }

    // A rule list that came from JSON can hold nulls, whatever its declared element type says.
    private static Expression Build(FilterRule? rule, ParameterExpression parameter, SpecificationParseOptions options)
    {
        if (rule is null)
            throw new SpecificationParseException("A filter group contains a null rule.");

        Expression body = rule.IsGroup
            ? BuildGroup(rule, rule.Rules, parameter, options)
            : BuildCondition(rule, parameter, options);
        return rule.Not ? Expression.Not(body) : body;
    }

    private static Expression BuildGroup(FilterRule group, List<FilterRule> rules, ParameterExpression parameter,
        SpecificationParseOptions options)
    {
        if (!string.IsNullOrEmpty(group.Field))
            throw new SpecificationParseException($"The rule for '{group.Field}' has both a field and nested rules.");

        bool isOr = FilterOperators.IsOr(group.Logic);

        // An empty AND holds for everything; an empty OR holds for nothing.
        if (rules.Count == 0)
            return Expression.Constant(!isOr);

        return Combine(rules, 0, rules.Count, isOr, parameter, options);
    }

    // Joins the rules as a balanced tree rather than a left-deep chain, so a long flat group stays
    // shallow enough for the recursive expression visitors that later walk it.
    private static Expression Combine(List<FilterRule> rules, int start, int count, bool isOr, ParameterExpression parameter,
        SpecificationParseOptions options)
    {
        if (count == 1)
            return Build(rules[start], parameter, options);

        int half = count / 2;
        Expression left = Combine(rules, start, count - half, isOr, parameter, options);
        Expression right = Combine(rules, start + count - half, half, isOr, parameter, options);
        return isOr ? Expression.OrElse(left, right) : Expression.AndAlso(left, right);
    }

    private static Expression BuildCondition(FilterRule rule, ParameterExpression parameter, SpecificationParseOptions options)
    {
        if (string.IsNullOrWhiteSpace(rule.Field))
            throw new SpecificationParseException("A filter rule needs either a field or nested rules.");

        if (!FilterOperators.TryNormalize(rule.Operator, out string? @operator, out bool negated))
            throw new SpecificationParseException($"Unknown operator '{rule.Operator}' on field '{rule.Field}'.");

        List<Expression> guards = [];
        Expression member = ResolveField(parameter, rule.Field, options, guards);
        object? value = FilterValues.Normalize(rule.Value);

        Expression condition = BuildOperator(rule.Field, @operator, member, value, options);

        // Guards run first so a null link in the path makes the condition false instead of throwing.
        for (int i = guards.Count - 1; i >= 0; i--)
            condition = Expression.AndAlso(guards[i], condition);

        return negated ? Expression.Not(condition) : condition;
    }

    private static Expression BuildOperator(string field, string @operator, Expression member, object? value,
        SpecificationParseOptions options)
    {
        return @operator switch
        {
            FilterOperators.Eq => BuildEquality(field, member, value, options),
            FilterOperators.Ne => Expression.Not(BuildEquality(field, member, value, options)),
            FilterOperators.Gt => BuildOrdering(field, ExpressionType.GreaterThan, member, Scalar(field, member.Type, value, options)),
            FilterOperators.Ge => BuildOrdering(field, ExpressionType.GreaterThanOrEqual, member, Scalar(field, member.Type, value, options)),
            FilterOperators.Lt => BuildOrdering(field, ExpressionType.LessThan, member, Scalar(field, member.Type, value, options)),
            FilterOperators.Le => BuildOrdering(field, ExpressionType.LessThanOrEqual, member, Scalar(field, member.Type, value, options)),
            FilterOperators.Between => BuildBetween(field, member, value, options),
            FilterOperators.Contains => member.Type == typeof(string)
                ? BuildStringCall(field, StringContains, member, value, options)
                : BuildCollectionContains(field, member, value, options),
            FilterOperators.StartsWith => BuildStringCall(field, StringStartsWith, member, value, options),
            FilterOperators.EndsWith => BuildStringCall(field, StringEndsWith, member, value, options),
            FilterOperators.In => BuildIn(field, member, value, options),
            FilterOperators.IsNull => CanBeNull(member.Type)
                ? Expression.Equal(member, Expression.Constant(null, member.Type))
                : Expression.Constant(false),
            _ => throw new SpecificationParseException($"Unknown operator '{@operator}' on field '{field}'.")
        };
    }

    private static Expression BuildEquality(string field, Expression member, object? value, SpecificationParseOptions options)
    {
        if (value is null)
        {
            if (!CanBeNull(member.Type))
                throw new SpecificationParseException($"Field '{field}' of type {member.Type.Name} cannot be compared to null.");

            return Expression.Equal(member, Expression.Constant(null, member.Type));
        }

        if (options.IgnoreCase && member.Type == typeof(string))
        {
            string lowered = ConvertToText(field, value).ToLower(CultureInfo.CurrentCulture);
            return Expression.AndAlso(
                NotNull(member),
                Expression.Equal(Expression.Call(member, StringToLower), ValueExpression(lowered, typeof(string), options)));
        }

        // == on two objects compares references, which a value from a filter never shares, and
        // object.Equals would tell the long 5 read from a filter apart from an int 5.
        if (member.Type == typeof(object))
            return Expression.Call(ValueEquals, member, Scalar(field, member.Type, value, options));

        return Expression.Equal(member, Scalar(field, member.Type, value, options));
    }

    private static Expression BuildOrdering(string field, ExpressionType comparison, Expression member, Expression value)
    {
        Type type = Nullable.GetUnderlyingType(member.Type) ?? member.Type;
        bool nullValue = value is ConstantExpression { Value: null };

        // string.Compare orders null first in memory, while SQL leaves a null row out of any comparison;
        // the guard makes both paths leave it out. A comparison with null itself is false for every row.
        if (type == typeof(string))
            return nullValue ? Expression.Constant(false) : Expression.AndAlso(
                NotNull(member),
                Expression.MakeBinary(comparison, Expression.Call(StringCompare, member, value), Expression.Constant(0)));

        if (type.IsEnum)
        {
            // Enums have no ordering operators of their own; compare their numeric values.
            Type numeric = Enum.GetUnderlyingType(type);
            if (member.Type != type)
                numeric = typeof(Nullable<>).MakeGenericType(numeric);

            member = Expression.Convert(member, numeric);
            value = Expression.Convert(value, numeric);
        }

        try
        {
            Expression ordering = Expression.MakeBinary(comparison, member, value);
            if (Nullable.GetUnderlyingType(member.Type) is null)
                return ordering;

            // A lifted comparison is false for null in memory but unknown in SQL, so its negation would
            // drop the null row on providers that do not compensate. The guard makes the negation
            // "IS NULL OR ...", and a comparison with null itself is false for every row.
            return nullValue ? Expression.Constant(false) : Expression.AndAlso(NotNull(member), ordering);
        }
        catch (InvalidOperationException)
        {
            throw new SpecificationParseException($"Field '{field}' of type {type.Name} cannot be ordered, so it does not support this operator.");
        }
    }

    private static Expression BuildBetween(string field, Expression member, object? value, SpecificationParseOptions options)
    {
        List<object?>? bounds = FilterValues.ToList(value);
        if (bounds is not [_, _])
            throw new SpecificationParseException($"'between' on field '{field}' needs exactly two values.");

        return Expression.AndAlso(
            BuildOrdering(field, ExpressionType.GreaterThanOrEqual, member, Scalar(field, member.Type, bounds[0], options)),
            BuildOrdering(field, ExpressionType.LessThanOrEqual, member, Scalar(field, member.Type, bounds[1], options)));
    }

    private static Expression BuildStringCall(string field, MethodInfo method, Expression member, object? value,
        SpecificationParseOptions options)
    {
        if (member.Type != typeof(string))
            throw new SpecificationParseException($"'{method.Name.ToLowerInvariant()}' needs a text field, but '{field}' is {member.Type.Name}.");

        if (value is null)
            throw new SpecificationParseException($"'{method.Name.ToLowerInvariant()}' on field '{field}' needs a value.");

        string text = ConvertToText(field, value);
        Expression target = member;

        if (options.IgnoreCase)
        {
            text = text.ToLower(CultureInfo.CurrentCulture);
            target = Expression.Call(member, StringToLower);
        }

        // In memory a null string would throw; a database treats the comparison as false. Make both agree.
        return Expression.AndAlso(NotNull(member), Expression.Call(target, method, ValueExpression(text, typeof(string), options)));
    }

    private static Expression BuildCollectionContains(string field, Expression member, object? value, SpecificationParseOptions options)
    {
        Type elementType = FindElementType(member.Type)
            ?? throw new SpecificationParseException($"'contains' needs a text or collection field, but '{field}' is {member.Type.Name}.");

        // A collection that is a value type (ImmutableArray<T>, for one) has to be boxed to be passed as IEnumerable<T>.
        Expression source = member.Type.IsValueType
            ? Expression.Convert(member, typeof(IEnumerable<>).MakeGenericType(elementType))
            : member;

        Expression contains = Expression.Call(
            EnumerableContains.MakeGenericMethod(elementType), source, Scalar(field, elementType, value, options));

        // As for text: a null collection contains nothing, rather than throwing in memory. The
        // decompiler drops this guard when it reads a filter back, so it has to be restored here.
        return CanBeNull(member.Type) ? Expression.AndAlso(NotNull(member), contains) : contains;
    }

    private static Expression BuildIn(string field, Expression member, object? value, SpecificationParseOptions options)
    {
        List<object?> values = FilterValues.ToList(value)
            ?? throw new SpecificationParseException($"'in' on field '{field}' needs a list of values.");

        if (values.Count == 0)
            return Expression.Constant(false);

        bool ignoreCase = options.IgnoreCase && member.Type == typeof(string);

        // Activator.CreateInstance returns null only for Nullable<T>, and this is always a List<T>.
        IList typed = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(member.Type))!;

        foreach (object? item in values)
        {
            object? converted = FilterValues.Convert(item, member.Type, field);
            typed.Add(ignoreCase && converted is not null ? ((string)converted).ToLower(CultureInfo.CurrentCulture) : converted);
        }

        Expression candidate = ignoreCase ? Expression.Call(member, StringToLower) : member;
        Expression contains = Expression.Call(
            EnumerableContains.MakeGenericMethod(member.Type), Expression.Constant(typed), candidate);

        return ignoreCase ? Expression.AndAlso(NotNull(member), contains) : contains;
    }

    private static Expression Scalar(string field, Type type, object? value, SpecificationParseOptions options)
    {
        if (value is IList)
            throw new SpecificationParseException($"Field '{field}' was given a list where a single value is expected.");

        return ValueExpression(FilterValues.Convert(value, type, field), type, options);
    }

    private static Expression ValueExpression(object? value, Type type, SpecificationParseOptions options)
    {
        return options.ParameterizeValues && value is not null
            ? CapturedValue.Read(value, type)
            : Expression.Constant(value, type);
    }

    // The callers have ruled out a null value, so the text is null only when a value's own ToString returns null.
    private static string ConvertToText(string field, object value)
    {
        return (string)FilterValues.Convert(value, typeof(string), field)!;
    }

    private static Expression ResolveField(ParameterExpression parameter, string field, SpecificationParseOptions options,
        List<Expression> guards)
    {
        string path = field.Trim();

        if (options.AllowedFields is not null && !options.AllowedFields.Contains(path, StringComparer.OrdinalIgnoreCase))
            throw new SpecificationParseException($"Field '{path}' is not allowed in filters.");

        Expression current = parameter;
        string[] segments = path.Split('.');
        if (segments.Length > MaxPathSegments)
            throw new SpecificationParseException($"A field path has more than {MaxPathSegments} segments.");

        for (int i = 0; i < segments.Length; i++)
        {
            MemberInfo member = FindMember(current.Type, segments[i])
                ?? throw new SpecificationParseException($"Unknown field '{path}': type {current.Type.Name} has no public member '{segments[i]}'.");

            current = Expression.MakeMemberAccess(current, member);

            if (options.NullSafeNavigation && i < segments.Length - 1 && CanBeNull(current.Type))
                guards.Add(NotNull(current));
        }

        return current;
    }

    private static MemberInfo? FindMember(Type type, string name)
    {
        if (name.Length == 0)
            return null;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;

        MemberInfo? exact;
        try
        {
            exact = (MemberInfo?)type.GetProperty(name, flags) ?? type.GetField(name, flags);
        }
        catch (AmbiguousMatchException)
        {
            // Two indexers, or a property hidden by another of a different type.
            throw new SpecificationParseException($"Ambiguous field '{name}': type {type.Name} has more than one public member with that name.");
        }

        if (exact is not null)
            return IsReadable(exact) ? exact : null;

        List<MemberInfo> candidates = type.GetProperties(flags).Cast<MemberInfo>().Concat(type.GetFields(flags))
            .Where(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase) && IsReadable(m))
            .ToList();

        return candidates.Count == 1 ? candidates[0] : null;
    }

    private static bool IsReadable(MemberInfo member)
    {
        return member is not PropertyInfo property || (property.GetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0);
    }

    private static Type? FindElementType(Type type)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            return type.GetGenericArguments()[0];

        return type.GetInterfaces()
            .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
    }

    private static MethodInfo StringMethod(string name, params Type[] parameterTypes)
    {
        return typeof(string).GetMethod(name, parameterTypes)
            ?? throw new MissingMethodException(typeof(string).FullName, name);
    }

    private static Expression NotNull(Expression expression)
    {
        return Expression.NotEqual(expression, Expression.Constant(null, expression.Type));
    }

    private static bool CanBeNull(Type type)
    {
        return !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;
    }
}
