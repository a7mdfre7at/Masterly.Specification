using System.Globalization;

namespace Masterly.Specification;

/// <summary>
/// Value arithmetic for counterfactual search: converting a constant to a member's type, stepping to
/// the adjacent value at the constant's own precision, and measuring how far two values are apart.
/// </summary>
internal static class CounterfactualValues
{
    internal static bool CanBeNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

    internal static List<object> ConvertTo(object value, Type target)
    {
        Type type = Nullable.GetUnderlyingType(target) ?? target;
        List<object> results = [];

        if (type.IsInstanceOfType(value))
        {
            results.Add(value);
        }
        else if (type.IsEnum)
        {
            if (IsIntegral(value.GetType()))
                results.Add(Enum.ToObject(type, value));
        }
        else if (type == typeof(char) && IsIntegral(value.GetType()) && TryChange(value, type) is { } character)
        {
            results.Add(character);
        }
        else if (IsNumeric(type) && IsNumeric(value.GetType()))
        {
            // (double)x.Age > 17.5 is satisfied by 18 and violated by 17: both sides of the boundary matter.
            double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            object? exact = TryChange(value, type);

            if (exact is not null && Convert.ToDouble(exact, CultureInfo.InvariantCulture) == number)
            {
                results.Add(exact);
            }
            else if (exact is float single)
            {
                // A float member compared with a double constant: the nearest float and its neighbours.
                results.Add(MathF.BitDecrement(single));
                results.Add(single);
                results.Add(MathF.BitIncrement(single));
            }
            else
            {
                if (TryChange(Math.Floor(number), type) is { } floor)
                    results.Add(floor);
                if (TryChange(Math.Ceiling(number), type) is { } ceiling)
                    results.Add(ceiling);
            }
        }
        else if (type == typeof(DateTime) && value is DateTimeOffset offset)
        {
            // x.Published >= x.Created converts x.Created to DateTimeOffset: the same instant as a DateTime.
            results.Add(offset.UtcDateTime);
        }
        else if (TryConvertBack(value, type) is { } converted)
        {
            // x.Long > x.Limit converts x.Long to Int128: an Int128 that converts back to itself reaches x.Long.
            results.Add(converted);
        }

        return results;
    }

    internal static IEnumerable<object> StandIns(Type target)
    {
        Type type = Nullable.GetUnderlyingType(target) ?? target;

        if (type == typeof(bool))
            return [true, false];

        if (type.IsEnum)
            return Enum.GetValues(type).Cast<object>().Take(64);

        return [];
    }

    internal static object? Example(Type target)
    {
        Type type = Nullable.GetUnderlyingType(target) ?? target;

        if (type == typeof(string))
            return string.Empty;

        return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
    }

    /// <summary>
    /// Steps one unit away from a value: 1 for integers (including <see cref="Int128"/> and <see cref="UInt128"/>)
    /// and characters, the adjacent representable value for <see cref="Half"/>, one unit of the last written digit for
    /// decimals and floating-point numbers (18.5 steps by 0.1, or the adjacent representable value when that
    /// digit is out of reach), a day for a date at midnight.
    /// </summary>
    internal static bool TryStep(object value, int direction, out object? result)
    {
        try
        {
            result = value switch
            {
                int number => checked(number + direction),
                long number => checked(number + direction),
                short number => checked((short)(number + direction)),
                sbyte number => checked((sbyte)(number + direction)),
                byte number => checked((byte)(number + direction)),
                ushort number => checked((ushort)(number + direction)),
                uint number => checked((uint)(number + direction)),
                ulong number => direction > 0 ? checked(number + 1) : checked(number - 1),
                Int128 number => checked(number + direction),
                UInt128 number => direction > 0 ? checked(number + 1) : checked(number - 1),
                Half number => direction > 0 ? Half.BitIncrement(number) : Half.BitDecrement(number),
                char character => checked((char)(character + direction)),
                decimal number => number + direction * new decimal(1, 0, 0, false, number.Scale),
                double number => StepFloatingPoint(number, direction, single: false),
                float number => (float)StepFloatingPoint(number, direction, single: true),
                DateTime moment => moment.Add(Granularity(moment.TimeOfDay.Ticks, days: true) * direction),
                DateTimeOffset moment => moment.Add(Granularity(moment.TimeOfDay.Ticks, days: true) * direction),
                DateOnly date => date.AddDays(direction),
                TimeOnly time => StepTime(time, direction),
                TimeSpan span => span + Granularity(span.Ticks, days: false) * direction,
                _ => null
            };
        }
        catch (Exception exception) when (exception is OverflowException or ArgumentOutOfRangeException)
        {
            result = null;
        }

        return result is not null;
    }

    internal static bool TryToNumber(object? value, out double number)
    {
        switch (value)
        {
            case DateTime moment:
                number = moment.Ticks;
                return true;
            case DateTimeOffset moment:
                number = moment.UtcTicks;
                return true;
            case DateOnly date:
                number = date.DayNumber;
                return true;
            case TimeOnly time:
                number = time.Ticks;
                return true;
            case TimeSpan span:
                number = span.Ticks;
                return true;
            case not null when IsNumeric(value.GetType()):
                number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return true;
            default:
                number = 0;
                return false;
        }
    }

    private static double StepFloatingPoint(double number, int direction, bool single)
    {
        if (!double.IsFinite(number))
            throw new OverflowException();

        string text = single
            ? ((float)number).ToString("R", CultureInfo.InvariantCulture)
            : number.ToString("R", CultureInfo.InvariantCulture);

        int point = text.IndexOf('.');
        int digits = point < 0 ? 0 : text.Length - point - 1;

        // Math.Round accepts at most 15 digits before .NET 11.
        if (!text.Contains('E') && digits <= 15)
        {
            double stepped = Math.Round(number + direction * Math.Pow(10, -digits), digits);
            if (single)
                stepped = (float)stepped;

            // A step under half a unit in the last place rounds back to the number itself.
            if (direction > 0 ? stepped > number : stepped < number)
                return stepped;
        }

        if (single)
            return direction > 0 ? MathF.BitIncrement((float)number) : MathF.BitDecrement((float)number);

        return direction > 0 ? Math.BitIncrement(number) : Math.BitDecrement(number);
    }

    private static TimeOnly StepTime(TimeOnly time, int direction)
    {
        TimeSpan step = Granularity(time.Ticks, days: false);
        long ticks = time.Ticks + step.Ticks * direction;

        if (ticks < 0 || ticks > TimeOnly.MaxValue.Ticks)
            throw new OverflowException();

        return new TimeOnly(ticks);
    }

    private static TimeSpan Granularity(long ticks, bool days)
    {
        if (days && ticks % TimeSpan.TicksPerDay == 0)
            return TimeSpan.FromDays(1);

        return ticks % TimeSpan.TicksPerSecond == 0 ? TimeSpan.FromSeconds(1) : TimeSpan.FromTicks(1);
    }

    private static object? TryChange(object value, Type type)
    {
        try
        {
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is OverflowException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static object? TryConvertBack(object value, Type type)
    {
        try
        {
            object? converted = Expression.Convert(Expression.Parameter(value.GetType()), type).Method?.Invoke(null, [value]);
            return converted is not null && Equals(Expression.Convert(Expression.Parameter(type), value.GetType()).Method?.Invoke(null, [converted]), value) ? converted : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Reflection.TargetInvocationException)
        {
            return null;
        }
    }

    private static bool IsIntegral(Type type) => Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.UInt64;

    private static bool IsNumeric(Type type) =>
        !type.IsEnum && Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;
}
