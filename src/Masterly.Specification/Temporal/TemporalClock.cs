using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// The clock that relative-time specifications read. It is embedded in expressions as a constant whose
/// properties are read on every evaluation, so a specification built once keeps tracking the current
/// time, and query providers send the value as a parameter.
/// </summary>
internal sealed class TemporalClock
{
    private static readonly MethodInfo DateTimeAdd =
        typeof(DateTime).GetMethod(nameof(DateTime.Add), [typeof(TimeSpan)])
        ?? throw new MissingMethodException(nameof(DateTime), nameof(DateTime.Add));

    private static readonly MethodInfo DateTimeOffsetAdd =
        typeof(DateTimeOffset).GetMethod(nameof(DateTimeOffset.Add), [typeof(TimeSpan)])
        ?? throw new MissingMethodException(nameof(DateTimeOffset), nameof(DateTimeOffset.Add));

    private readonly TimeProvider _timeProvider;

    internal TemporalClock(TimeProvider? timeProvider)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Gets the current UTC date and time.</summary>
    public DateTime CurrentUtc => _timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>Gets midnight at the start of the current local day.</summary>
    public DateTime StartOfToday => _timeProvider.GetLocalNow().Date;

    /// <summary>Gets the last tick of the current local day.</summary>
    public DateTime LastTickOfToday => StartOfToday.AddDays(1).AddTicks(-1);

    /// <summary>Gets the current instant.</summary>
    public DateTimeOffset CurrentInstant => _timeProvider.GetUtcNow();

    /// <summary>Gets the current local date and time.</summary>
    public DateTime CurrentLocal => _timeProvider.GetLocalNow().DateTime;

    /// <summary>Gets the current instant, expressed in the local time zone.</summary>
    public DateTimeOffset CurrentLocalInstant => _timeProvider.GetLocalNow();

    /// <summary>Gets the current local date.</summary>
    public DateOnly CurrentDate => DateOnly.FromDateTime(_timeProvider.GetLocalNow().Date);

    internal TimeProvider Provider => _timeProvider;

    internal Expression UtcNow()
    {
        return Read(nameof(CurrentUtc));
    }

    internal Expression UtcNowPlus(TimeSpan offset)
    {
        return Expression.Call(UtcNow(), DateTimeAdd, Expression.Constant(offset));
    }

    internal Expression Today()
    {
        return Read(nameof(StartOfToday));
    }

    internal Expression EndOfToday()
    {
        return Read(nameof(LastTickOfToday));
    }

    internal Expression Now()
    {
        return Read(nameof(CurrentInstant));
    }

    internal Expression NowPlus(TimeSpan offset)
    {
        return Expression.Call(Now(), DateTimeOffsetAdd, Expression.Constant(offset));
    }

    internal Expression Date()
    {
        return Read(nameof(CurrentDate));
    }

    private Expression Read(string property)
    {
        return Expression.Property(Expression.Constant(this), property);
    }
}
