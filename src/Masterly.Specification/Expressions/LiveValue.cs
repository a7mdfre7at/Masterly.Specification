namespace Masterly.Specification;

/// <summary>
/// Holds a value that is recomputed on every read, so an expression built once keeps following it.
/// </summary>
internal sealed class LiveValue<TValue>
{
    private readonly Func<TValue> _provider;

    internal LiveValue(Func<TValue> provider)
    {
        _provider = provider;
    }

    public TValue Value => _provider();

    internal static Expression Read(Func<TValue> provider)
    {
        return Expression.Property(Expression.Constant(new LiveValue<TValue>(provider)), nameof(Value));
    }
}
