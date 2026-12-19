using System.Collections;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Masterly.Specification;

/// <summary>
/// Turns a predicate expression back into a <see cref="FilterRule"/> so it can be stored or sent
/// elsewhere. Supported shapes are AND / OR / NOT over: comparisons between a member path and a value,
/// null checks, <c>Contains</c> / <c>StartsWith</c> / <c>EndsWith</c> on strings, membership in a list
/// of values, and bare boolean members. Conditions whose meaning a rule cannot keep are refused with a
/// <see cref="NotSupportedException"/>: conversions that change values, collections that are not known to
/// match with the default equality of their elements, and reads of the clock.
/// </summary>
internal static class FilterDecompiler
{
    internal static FilterRule Decompile<T>(Expression<Func<T, bool>> expression)
    {
        ClockFinder clocks = new();
        clocks.Visit(expression);
        if (clocks.Found)
            throw new NotSupportedException(
                "The specification reads the clock; a filter rule stores fixed values and would stop following it.");

        Expression<Func<T, bool>> inlined = CapturedValueInliner.Inline(SpanCallNormalizer.Normalize(expression));
        return new Reader(inlined.Parameters[0]).Read(inlined.Body);
    }

    private sealed class Reader(ParameterExpression parameter)
    {
        internal FilterRule Read(Expression expression)
        {
            expression = StripConversions(expression);

            return expression.NodeType switch
            {
                ExpressionType.AndAlso => ReadGroup(expression, false),
                ExpressionType.OrElse => ReadGroup(expression, true),
                ExpressionType.Not => Read(((UnaryExpression)expression).Operand).Negate(),
                ExpressionType.Constant when ((ConstantExpression)expression).Value is bool constant =>
                    constant ? FilterRule.And() : FilterRule.Or(),
                ExpressionType.Equal or ExpressionType.NotEqual
                    or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                    or ExpressionType.LessThan or ExpressionType.LessThanOrEqual => ReadComparison((BinaryExpression)expression),
                ExpressionType.Call => ReadCall((MethodCallExpression)expression),
                ExpressionType.MemberAccess => ReadMember((MemberExpression)expression),
                _ => throw Unsupported(expression)
            };
        }

        private FilterRule ReadGroup(Expression junction, bool isOr)
        {
            List<Expression> terms = [];
            ExpressionSimplifier.Flatten(junction, junction.NodeType, terms);

            // Each term is read once: reading the next term again as a look-ahead doubles the work per
            // nesting level.
            List<FilterRule> read = terms.ConvertAll(Read);
            List<FilterRule> rules = [with(capacity: terms.Count)];
            for (int i = 0; i < terms.Count; i++)
            {
                FilterRule rule = read[i];

                // "Name != null && Name.Contains(x)" is how string tests are made null-safe; the guard
                // is implied by the test and is added again when the rule is compiled. A negated test
                // does not imply it (the compiled negation is true for null), so the guard is kept.
                if (!isOr && i + 1 < terms.Count && IsNotNullCheck(rule))
                {
                    FilterRule next = read[i + 1];
                    if (IsStringTest(next) && string.Equals(next.Field, rule.Field, StringComparison.Ordinal))
                        continue;
                }

                rules.Add(rule);
            }

            if (rules.Count == 1)
                return rules[0];

            return new FilterRule { Logic = isOr ? FilterOperators.Or : FilterOperators.And, Rules = rules };
        }

        private FilterRule ReadComparison(BinaryExpression comparison)
        {
            Expression left = StripConversions(comparison.Left);
            Expression right = StripConversions(comparison.Right);
            ExpressionType type = comparison.NodeType;

            if (!TryGetPath(left, out string? field))
            {
                if (!TryGetPath(right, out field))
                    throw Unsupported(comparison);

                // The value is on the left: mirror the comparison so the field comes first.
                (left, right) = (right, left);
                type = Mirror(type);
            }

            if (right is not ConstantExpression constant)
                throw Unsupported(comparison);

            object? value = ToRuleValue(constant.Value, left.Type);

            if (value is null)
            {
                return type switch
                {
                    ExpressionType.Equal => FilterRule.Condition(field, FilterOperators.IsNull),
                    ExpressionType.NotEqual => FilterRule.Condition(field, FilterOperators.IsNull).Negate(),
                    _ => throw Unsupported(comparison)
                };
            }

            return FilterRule.Condition(field, OperatorName(type), value);
        }

        private FilterRule ReadCall(MethodCallExpression call)
        {
            string name = call.Method.Name;

            // text.Contains("x"), text.StartsWith("x"), text.EndsWith("x")
            if (call is { Object: Expression text, Arguments: [Expression pattern] } && call.Method.DeclaringType == typeof(string)
                && name is nameof(string.Contains) or nameof(string.StartsWith) or nameof(string.EndsWith)
                && TryGetPath(text, out string? textField)
                && StripConversions(pattern) is ConstantExpression { Value: string textValue })
            {
                return FilterRule.Condition(textField, name.ToLowerInvariant(), textValue);
            }

            // The equality FilterCompiler builds for a member typed object.
            if (call.Method == FilterCompiler.ValueEquals && TryGetPath(call.Arguments[0], out string? objectField)
                && call.Arguments[1] is ConstantExpression objectValue)
                return FilterRule.Condition(objectField, FilterOperators.Eq, objectValue.Value);

            if (name != nameof(Enumerable.Contains))
                throw Unsupported(call);

            // Enumerable.Contains(source, item), MemoryExtensions.Contains(span, item) and collection.Contains(item)
            (Expression source, Expression item) = call switch
            {
                { Object: null, Arguments: [Expression first, Expression second] } => (StripConversions(first), StripConversions(second)),
                { Object: Expression instance, Arguments: [Expression argument] } => (StripConversions(instance), StripConversions(argument)),
                _ => throw Unsupported(call)
            };

            // values.Contains(x.Field)
            if (source is ConstantExpression { Value: IEnumerable sequence and not string } && TryGetPath(item, out string? memberField))
            {
                if (HasOwnComparer(sequence, call.Arguments[^1].Type))
                    throw Unsupported(call);

                List<object?> items = sequence.Cast<object?>().Select(v => ToRuleValue(v, item.Type)).ToList();
                return FilterRule.Condition(memberField, FilterOperators.In, items);
            }

            // x.Tags.Contains(value)
            if (TryGetPath(source, out string? collectionField) && item is ConstantExpression element)
                return FilterRule.Condition(collectionField, FilterOperators.Contains, ToRuleValue(element.Value, item.Type));

            throw Unsupported(call);
        }

        private FilterRule ReadMember(MemberExpression member)
        {
            // x.Score.HasValue
            if (member is { Member.Name: "HasValue", Expression: Expression nullable }
                && Nullable.GetUnderlyingType(nullable.Type) is not null
                && TryGetPath(nullable, out string? nullableField))
                return FilterRule.Condition(nullableField, FilterOperators.IsNull).Negate();

            if (member.Type == typeof(bool) && TryGetPath(member, out string? field))
                return FilterRule.Condition(field, FilterOperators.Eq, true);

            throw Unsupported(member);
        }

        private bool TryGetPath(Expression expression, [NotNullWhen(true)] out string? path)
        {
            path = null;
            List<string> segments = [];
            Expression? current = StripConversions(expression);

            while (current is MemberExpression member)
            {
                // Score.Value on a nullable is just Score, but only as the last segment: Start.Value.Year keeps
                // its Value, because a nullable has no Year of its own.
                bool isNullableValue = member is { Member.Name: "Value", Expression: Expression nullable }
                    && Nullable.GetUnderlyingType(nullable.Type) is not null;

                if (!isNullableValue || segments.Count > 0)
                    segments.Insert(0, member.Member.Name);

                // A static member has no instance to walk up to.
                current = member.Expression is Expression instance ? StripConversions(instance) : null;
            }

            if (current != parameter || segments.Count == 0)
                return false;

            path = string.Join(".", segments);
            return true;
        }

        private static bool IsNotNullCheck(FilterRule rule)
        {
            return rule is { IsGroup: false, Not: true, Operator: FilterOperators.IsNull };
        }

        private static bool IsStringTest(FilterRule rule)
        {
            return rule is
            {
                IsGroup: false,
                Not: false,
                Operator: FilterOperators.Contains or FilterOperators.StartsWith or FilterOperators.EndsWith
            };
        }

        // The compiler lowers enum comparisons to integers; restore the member name so the rule reads well.
        private static object? ToRuleValue(object? value, Type memberType)
        {
            if (value is null)
                return null;

            Type type = Nullable.GetUnderlyingType(memberType) ?? memberType;

            if (value is Enum)
                return value.ToString();

            if (type.IsEnum)
            {
                try
                {
                    return Enum.ToObject(type, value).ToString();
                }
                catch (ArgumentException)
                {
                    return value;
                }
            }

            // A member widened for the comparison: the value must convert back to the member's type exactly.
            if (value.GetType() != type && IsExactWidening(type, value.GetType()))
            {
                try
                {
                    if (Convert.ChangeType(Convert.ChangeType(value, type, CultureInfo.InvariantCulture), value.GetType(),
                            CultureInfo.InvariantCulture).Equals(value))
                        return value;
                }
                catch (OverflowException)
                {
                }

                throw new NotSupportedException(
                    $"The value {value} cannot be compared with a {type.Name} member in a filter rule without changing its meaning.");
            }

            return value;
        }

        // A rule's list matches with the element type's default equality. Only the collections known to match the
        // same way can become one: arrays, List, ReadOnlyCollection, ImmutableArray, ImmutableList, and HashSet,
        // SortedSet or FrozenSet with the default comparer. Any other collection (a set with its own comparer,
        // dictionary keys, an immutable set's key comparer) may match values the list would not.
        private static bool HasOwnComparer(object collection, Type element)
        {
            Type type = collection.GetType();
            if (type.IsArray)
                return false;

            Type? definition = type.IsGenericType ? type.GetGenericTypeDefinition() : null;
            if (definition == typeof(List<>) || definition == typeof(ReadOnlyCollection<>)
                || definition == typeof(ImmutableArray<>) || definition == typeof(ImmutableList<>))
                return false;

            // A FrozenSet is an instance of an internal type derived from FrozenSet<T>.
            Type? frozen = type.BaseType;
            while (frozen is not null && !(frozen.IsGenericType && frozen.GetGenericTypeDefinition() == typeof(FrozenSet<>)))
                frozen = frozen.BaseType;

            Type? set = definition == typeof(HashSet<>) || definition == typeof(SortedSet<>) ? type : frozen;
            if (set is null)
                return true;

            object comparer = set.GetProperty("Comparer")!.GetValue(collection)!;
            return !comparer.Equals(typeof(EqualityComparer<>).MakeGenericType(element).GetProperty("Default")!.GetValue(null))
                && !comparer.Equals(typeof(Comparer<>).MakeGenericType(element).GetProperty("Default")!.GetValue(null));
        }

        // Removes quotes and the conversions that keep every value distinct and in order: identity, reference,
        // boxing, nullable lifting, enum to its underlying type and exact numeric widening. Any other conversion
        // changes what the condition means, so it stays and the reader refuses it.
        private static Expression StripConversions(Expression expression)
        {
            while (expression is UnaryExpression { NodeType: ExpressionType.Quote or ExpressionType.Convert or ExpressionType.ConvertChecked } unary
                && (unary.NodeType == ExpressionType.Quote || LosesNothing(unary.Operand.Type, unary.Type)))
                expression = unary.Operand;

            // A conversion of a constant, such as (decimal)capturedDouble, has no member whose values it could
            // change: it is a value. One that fails to convert stays, and the reader refuses it.
            if (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Operand: ConstantExpression } conversion)
            {
                try
                {
                    return Expression.Constant(
                        Expression.Lambda<Func<object?>>(Expression.Convert(conversion, typeof(object))).Compile(true)(), conversion.Type);
                }
                catch (OverflowException)
                {
                }
            }

            return expression;
        }

        private static bool LosesNothing(Type from, Type to)
        {
            if (to.IsAssignableFrom(from))
                return true;

            Type? fromUnderlying = Nullable.GetUnderlyingType(from);
            Type? toUnderlying = Nullable.GetUnderlyingType(to);

            // Unwrapping a nullable throws for null, where a rule would not.
            if (fromUnderlying is not null && toUnderlying is null)
                return false;

            Type source = fromUnderlying ?? from;
            Type target = toUnderlying ?? to;

            if (source.IsEnum || target.IsEnum)
                return source.IsEnum && Enum.GetUnderlyingType(source) == target;

            return IsExactWidening(source, target);
        }

        // Numeric conversions that represent every value of the source exactly and keep their order.
        private static bool IsExactWidening(Type source, Type target)
        {
            TypeCode to = Type.GetTypeCode(target);
            return Type.GetTypeCode(source) switch
            {
                TypeCode.SByte => to is TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal,
                TypeCode.Byte => to is TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64
                    or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal,
                TypeCode.Int16 => to is TypeCode.Int32 or TypeCode.Int64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal,
                TypeCode.UInt16 => to is TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64
                    or TypeCode.Single or TypeCode.Double or TypeCode.Decimal,

                // A char converts to and from integers only.
                TypeCode.Char => to is TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64,
                TypeCode.Int32 => to is TypeCode.Int64 or TypeCode.Double or TypeCode.Decimal,
                TypeCode.UInt32 => to is TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Double or TypeCode.Decimal,
                TypeCode.Int64 or TypeCode.UInt64 => to is TypeCode.Decimal,
                TypeCode.Single => to is TypeCode.Double,
                _ => false
            };
        }

        private static ExpressionType Mirror(ExpressionType type)
        {
            return type switch
            {
                ExpressionType.GreaterThan => ExpressionType.LessThan,
                ExpressionType.GreaterThanOrEqual => ExpressionType.LessThanOrEqual,
                ExpressionType.LessThan => ExpressionType.GreaterThan,
                ExpressionType.LessThanOrEqual => ExpressionType.GreaterThanOrEqual,
                _ => type
            };
        }

        private static string OperatorName(ExpressionType type)
        {
            return type switch
            {
                ExpressionType.Equal => FilterOperators.Eq,
                ExpressionType.NotEqual => FilterOperators.Ne,
                ExpressionType.GreaterThan => FilterOperators.Gt,
                ExpressionType.GreaterThanOrEqual => FilterOperators.Ge,
                ExpressionType.LessThan => FilterOperators.Lt,
                _ => FilterOperators.Le
            };
        }

        private NotSupportedException Unsupported(Expression expression)
        {
            return new NotSupportedException(
                $"'{ExpressionFormatter.Format(expression, parameter)}' cannot be expressed as a filter rule. "
                + "Supported conditions compare a member with a value, test it for null, test a string with "
                + "Contains/StartsWith/EndsWith, or test membership in a list.");
        }
    }

    private sealed class ClockFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            Found |= node.Value is TemporalClock;
            return node;
        }
    }
}
