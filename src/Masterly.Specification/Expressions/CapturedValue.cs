namespace Masterly.Specification;

/// <summary>
/// Holds a value so that an expression can read it through a member access instead of embedding it as
/// a constant. Query providers translate such a read into a query parameter rather than a literal,
/// which keeps query plans reusable.
/// </summary>
internal sealed class CapturedValue<TValue>
{
    public TValue Value;

    internal CapturedValue(TValue value)
    {
        Value = value;
    }

    internal static Expression Read(TValue value)
    {
        return Expression.Field(Expression.Constant(new CapturedValue<TValue>(value)), nameof(Value));
    }
}

/// <summary>
/// Non-generic counterpart of <see cref="CapturedValue{TValue}"/> for values whose type is only known at run time.
/// </summary>
internal static class CapturedValue
{
    internal static Expression Read(object value, Type type)
    {
        return Expression.Convert(CapturedValue<object>.Read(value), type);
    }
}
