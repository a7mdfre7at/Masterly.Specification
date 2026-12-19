using System.Globalization;

namespace Masterly.Specification;

/// <summary>
/// Writes a <see cref="FilterRule"/> in the text filter language.
/// </summary>
internal static class FilterTextWriter
{
    internal static string Write(FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return rule.IsGroup ? WriteGroup(rule, rule.Rules) : WriteCondition(rule);
    }

    private static string WriteGroup(FilterRule group, List<FilterRule> rules)
    {
        bool isOr = FilterOperators.IsOr(group.Logic);

        if (rules.Count == 0)
            return isOr != group.Not ? "false" : "true";

        string separator = isOr ? " or " : " and ";
        string text = string.Join(separator, rules.Select(rule => WriteOperand(rule, isOr)));

        if (!group.Not)
            return text;

        return "not (" + text + ")";
    }

    // An OR inside an AND needs parentheses to keep its meaning; an AND inside an OR gets them for clarity.
    // A group of one rule is written as that rule, so the decision is made on the rule it wraps.
    private static string WriteOperand(FilterRule rule, bool parentIsOr)
    {
        string text = Write(rule);
        while (rule is { Not: false, Rules: [FilterRule only] })
            rule = only;

        bool isNestedGroup = rule is { Not: false, Rules.Count: > 1 };

        return isNestedGroup && FilterOperators.IsOr(rule.Logic) != parentIsOr ? "(" + text + ")" : text;
    }

    private static string WriteCondition(FilterRule rule)
    {
        if (!FilterOperators.TryNormalize(rule.Operator, out string? @operator, out bool negated))
            throw new SpecificationParseException($"Unknown operator '{rule.Operator}' on field '{rule.Field}'.");

        negated ^= rule.Not;
        object? value = FilterValues.Normalize(rule.Value);
        string? field = rule.Field;

        return @operator switch
        {
            // A path is null-guarded inside the comparison, so for a null link not (A.B == 1) holds and A.B != 1 does not.
            FilterOperators.Eq or FilterOperators.Ne when negated && field?.Contains('.') == true =>
                Wrap(field + (@operator == FilterOperators.Eq ? " == " : " != ") + WriteValue(value), negated),
            FilterOperators.Eq => field + (negated ? " != " : " == ") + WriteValue(value),
            FilterOperators.Ne => field + (negated ? " == " : " != ") + WriteValue(value),
            FilterOperators.Gt => Wrap(field + " > " + WriteValue(value), negated),
            FilterOperators.Ge => Wrap(field + " >= " + WriteValue(value), negated),
            FilterOperators.Lt => Wrap(field + " < " + WriteValue(value), negated),
            FilterOperators.Le => Wrap(field + " <= " + WriteValue(value), negated),
            FilterOperators.Contains or FilterOperators.StartsWith or FilterOperators.EndsWith =>
                field + (negated ? " not " : " ") + @operator + " " + WriteValue(value),
            FilterOperators.In => WriteIn(field, value, negated),
            FilterOperators.Between => WriteBetween(field, value, negated),
            FilterOperators.IsNull => field + (negated ? " is not null" : " is null"),
            _ => throw new SpecificationParseException($"Unknown operator '{rule.Operator}' on field '{rule.Field}'.")
        };
    }

    // Without a list the rule does not compile; writing "in ()" would turn it into a filter that matches nothing.
    private static string WriteIn(string? field, object? value, bool negated)
    {
        List<object?> values = FilterValues.ToList(value)
            ?? throw new SpecificationParseException($"'in' on field '{field}' needs a list of values.");

        return field + (negated ? " not in (" : " in (") + string.Join(", ", values.Select(WriteValue)) + ")";
    }

    private static string WriteBetween(string? field, object? value, bool negated)
    {
        List<object?>? bounds = FilterValues.ToList(value);
        if (bounds is not [_, _])
            throw new SpecificationParseException($"'between' on field '{field}' needs exactly two values.");

        return field + (negated ? " not between " : " between ") + WriteValue(bounds[0]) + " and " + WriteValue(bounds[1]);
    }

    // Ordering comparisons are not flipped when negated: for a nullable field, not (X > 5) and X <= 5 differ.
    private static string Wrap(string comparison, bool negated)
    {
        return negated ? "not (" + comparison + ")" : comparison;
    }

    private static string WriteValue(object? value)
    {
        return FilterValues.Normalize(value) switch
        {
            null => "null",
            bool boolean => boolean ? "true" : "false",
            string text => Quote(text),
            DateTime dateTime => Quote(dateTime.ToString("o", CultureInfo.InvariantCulture)),
            DateTimeOffset dateTimeOffset => Quote(dateTimeOffset.ToString("o", CultureInfo.InvariantCulture)),
            DateOnly dateOnly => Quote(dateOnly.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            TimeOnly timeOnly => Quote(timeOnly.ToString("o", CultureInfo.InvariantCulture)),
            TimeSpan timeSpan => Quote(timeSpan.ToString("c", CultureInfo.InvariantCulture)),
            Enum member => Quote(member.ToString()),
            Guid guid => Quote(guid.ToString()),
            char character => Quote(character.ToString()),
            IFormattable number and (sbyte or byte or short or ushort or int or uint or long or ulong or decimal) =>
                number.ToString(null, CultureInfo.InvariantCulture),
            double number => WriteFloatingPoint(
                number.ToString("R", CultureInfo.InvariantCulture),
                digits => double.Parse(digits, CultureInfo.InvariantCulture) == number),
            float number => WriteFloatingPoint(
                number.ToString("R", CultureInfo.InvariantCulture),
                digits => float.Parse(digits, CultureInfo.InvariantCulture) == number),

            // Convert.ToString is null only when a value's own ToString returns null; such a value is
            // written as empty text, as string concatenation would show it.
            object other => Quote(Convert.ToString(other, CultureInfo.InvariantCulture) ?? string.Empty)
        };
    }

    // The language has no exponent notation, so the shortest text that reads back as the same
    // number is spelled out through a decimal. Values a decimal cannot hold exactly enough
    // (very large, very small, NaN, infinity) are written as quoted text instead.
    private static string WriteFloatingPoint(string roundTrip, Func<string, bool> readsBackEqual)
    {
        if (decimal.TryParse(roundTrip, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal exact))
        {
            // The same digits the parser will see, checked the way FilterValues reads them.
            string digits = exact.ToString(CultureInfo.InvariantCulture);
            if (readsBackEqual(digits))
                return digits;
        }

        return Quote(roundTrip);
    }

    private static string Quote(string text)
    {
        return "'" + text.Replace("\\", "\\\\").Replace("'", "''") + "'";
    }
}
