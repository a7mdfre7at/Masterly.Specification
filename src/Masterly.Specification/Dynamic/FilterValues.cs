using System.Collections;
using System.Globalization;
using System.Text.Json;

namespace Masterly.Specification;

/// <summary>
/// Normalises and converts the loosely typed values carried by filter rules.
/// </summary>
internal static class FilterValues
{
    /// <summary>
    /// Unwraps JSON elements, which is what <see cref="FilterRule.Value"/> holds after deserialization.
    /// </summary>
    internal static object? Normalize(object? value)
    {
        if (value is not JsonElement element)
            return value;

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => NormalizeNumber(element),
            JsonValueKind.Array => element.EnumerateArray().Select(static item => Normalize(item)).ToList(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => throw new SpecificationParseException("A filter value must be a string, number, boolean, null or an array of those.")
        };
    }

    internal static List<object?>? ToList(object? value)
    {
        value = Normalize(value);

        if (value is string || value is not IEnumerable sequence)
            return null;

        return sequence.Cast<object?>().Select(Normalize).ToList();
    }

    internal static object? Convert(object? raw, Type targetType, string field)
    {
        object? value = Normalize(raw);
        Type? nullableOf = Nullable.GetUnderlyingType(targetType);
        Type target = nullableOf ?? targetType;

        if (value is null)
        {
            if (targetType.IsValueType && nullableOf is null)
                throw Mismatch(raw, targetType, field);

            return null;
        }

        if (target.IsInstanceOfType(value))
            return value;

        try
        {
            if (value is string text)
                return FromString(text, target) ?? throw Mismatch(raw, targetType, field);

            if (value is bool)
                throw Mismatch(raw, targetType, field);

            if (target == typeof(string))
                return System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

            // An enum's type code is that of its underlying type, so a fraction is refused here too.
            if (IsWholeNumberType(target) && value is IConvertible && HasFraction(value))
                throw Mismatch(raw, targetType, field);

            if (target.IsEnum)
                return Enum.ToObject(target, System.Convert.ChangeType(value, Enum.GetUnderlyingType(target), CultureInfo.InvariantCulture));

            // On .NET 8 and .NET 10 the built-in conversion from decimal to a binary floating-point
            // type is not always correctly rounded, so a literal such as 123456789.12345679 could
            // come out one bit away. Reading its digits as text is exact on every runtime.
            if (value is decimal number && (target == typeof(double) || target == typeof(float)))
            {
                string digits = number.ToString(CultureInfo.InvariantCulture);

                // Two statements rather than one conditional, whose branches would both become double.
                if (target == typeof(double))
                    return double.Parse(digits, CultureInfo.InvariantCulture);

                return float.Parse(digits, CultureInfo.InvariantCulture);
            }

            // The other way round, .NET 11 converts a double to decimal exactly (0.1 becomes
            // 0.1000000000000000055511151231), while earlier runtimes round it. Going through the
            // shortest round-trip text gives the value as written, the same one the filter text reads.
            if (value is double or float && target == typeof(decimal))
                return decimal.Parse(((IFormattable)value).ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

            if (target.IsPrimitive || target == typeof(decimal))
                return System.Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is FormatException and not SpecificationParseException
            or OverflowException or InvalidCastException or ArgumentException)
        {
            throw Mismatch(raw, targetType, field, exception);
        }

        throw Mismatch(raw, targetType, field);
    }

    /// <summary>
    /// Equality for a member typed <see cref="object"/>. A filter reads a whole number as a long, so two
    /// numbers compare by value whatever their boxed types; anything else uses <see cref="object.Equals(object, object)"/>.
    /// </summary>
    internal static bool AreEqual(object? member, object? value)
    {
        if (!IsNumber(member) || !IsNumber(value))
            return Equals(member, value);

        if (member is double or float || value is double or float)
            return System.Convert.ToDouble(member, CultureInfo.InvariantCulture) == System.Convert.ToDouble(value, CultureInfo.InvariantCulture);

        return System.Convert.ToDecimal(member, CultureInfo.InvariantCulture) == System.Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    private static bool IsNumber(object? value)
    {
        return value is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;
    }

    // Each numeric type is boxed as itself, so the three cases cannot share one conditional expression.
    private static object NormalizeNumber(JsonElement element)
    {
        if (element.TryGetInt64(out long integer))
            return integer;
        if (element.TryGetDecimal(out decimal number) && KeepsDoubleValue(number, element.GetDouble()))
            return number;
        return element.GetDouble();
    }

    /// <summary>
    /// Whether a decimal reading of a number has the same value as a double reading of it. A decimal
    /// holds at most 28 decimal places, so a smaller number such as 1E-30 rounds, down to zero.
    /// </summary>
    internal static bool KeepsDoubleValue(decimal number, double value) =>
        double.Parse(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) == value;

    private static object? FromString(string text, Type target)
    {
        if (target.IsEnum)
            return Enum.Parse(target, text, true);
        if (target == typeof(Guid))
            return Guid.Parse(text);
        if (target == typeof(DateTime))
            return DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (target == typeof(DateTimeOffset))
            return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        if (target == typeof(DateOnly))
            return DateOnly.Parse(text, CultureInfo.InvariantCulture);
        if (target == typeof(TimeOnly))
            return TimeOnly.Parse(text, CultureInfo.InvariantCulture);
        if (target == typeof(TimeSpan))
            return TimeSpan.Parse(text, CultureInfo.InvariantCulture);
        if (target == typeof(bool))
            return bool.Parse(text);
        if (target == typeof(char) && text.Length == 1)
            return text[0];
        // The default styles of these three accept thousands separators, which would read '1,5' as 15.
        if (target == typeof(decimal))
            return decimal.Parse(text, NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
        if (target == typeof(double))
            return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (target == typeof(float))
            return float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (target.IsPrimitive && target != typeof(char))
            return System.Convert.ChangeType(text, target, CultureInfo.InvariantCulture);

        return null;
    }

    private static bool IsWholeNumberType(Type type)
    {
        return Type.GetTypeCode(type)
            is TypeCode.SByte or TypeCode.Byte
            or TypeCode.Int16 or TypeCode.UInt16
            or TypeCode.Int32 or TypeCode.UInt32
            or TypeCode.Int64 or TypeCode.UInt64;
    }

    private static bool HasFraction(object value)
    {
        return value switch
        {
            decimal number => decimal.Truncate(number) != number,
            double number => Math.Truncate(number) != number,
            float number => Math.Truncate(number) != number,
            _ => false
        };
    }

    private static SpecificationParseException Mismatch(object? raw, Type type, string field, Exception? inner = null)
    {
        Type shown = Nullable.GetUnderlyingType(type) ?? type;
        string value = Normalize(raw) is object normalized ? ExpressionFormatter.FormatValue(normalized) : "null";
        string message = $"Cannot use value {value} for field '{field}' of type {shown.Name}.";
        return inner is null ? new SpecificationParseException(message) : new SpecificationParseException(message, inner);
    }
}
