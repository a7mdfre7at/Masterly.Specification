namespace Masterly.Specification;

/// <summary>
/// Entry point for temporal (date/time) specifications.
/// </summary>
/// <remarks>
/// Relative-time methods such as <c>InThePast</c> and <c>WithinLastDays</c> read the clock each time the
/// specification is evaluated, not when it is built. Pass a <see cref="TimeProvider"/> to control that
/// clock, for example in tests.
/// </remarks>
public static class Temporal<T>
{
    /// <summary>
    /// Creates a temporal specification for a DateTime property.
    /// </summary>
    public static TemporalSpecification<T> For(Expression<Func<T, DateTime>> propertySelector)
    {
        return new TemporalSpecification<T>(propertySelector);
    }

    /// <summary>
    /// Creates a temporal specification for a DateTime property that reads the current time from
    /// <paramref name="timeProvider"/>, or from the system clock when it is <c>null</c>.
    /// </summary>
    public static TemporalSpecification<T> For(Expression<Func<T, DateTime>> propertySelector, TimeProvider? timeProvider)
    {
        return new TemporalSpecification<T>(propertySelector, timeProvider);
    }

    /// <summary>
    /// Creates a temporal specification for a nullable DateTime property.
    /// </summary>
    public static NullableTemporalSpecification<T> For(Expression<Func<T, DateTime?>> propertySelector)
    {
        return new NullableTemporalSpecification<T>(propertySelector);
    }

    /// <summary>
    /// Creates a temporal specification for a nullable DateTime property that reads the current time from
    /// <paramref name="timeProvider"/>, or from the system clock when it is <c>null</c>.
    /// </summary>
    public static NullableTemporalSpecification<T> For(Expression<Func<T, DateTime?>> propertySelector, TimeProvider? timeProvider)
    {
        return new NullableTemporalSpecification<T>(propertySelector, timeProvider);
    }

    /// <summary>
    /// Creates a temporal specification for a DateTimeOffset property.
    /// </summary>
    public static DateTimeOffsetSpecification<T> For(Expression<Func<T, DateTimeOffset>> propertySelector)
    {
        return new DateTimeOffsetSpecification<T>(propertySelector);
    }

    /// <summary>
    /// Creates a temporal specification for a DateTimeOffset property that reads the current time from
    /// <paramref name="timeProvider"/>, or from the system clock when it is <c>null</c>.
    /// </summary>
    public static DateTimeOffsetSpecification<T> For(Expression<Func<T, DateTimeOffset>> propertySelector, TimeProvider? timeProvider)
    {
        return new DateTimeOffsetSpecification<T>(propertySelector, timeProvider);
    }

    /// <summary>
    /// Creates a temporal specification for a DateOnly property.
    /// </summary>
    public static DateOnlySpecification<T> For(Expression<Func<T, DateOnly>> propertySelector)
    {
        return new DateOnlySpecification<T>(propertySelector);
    }

    /// <summary>
    /// Creates a temporal specification for a DateOnly property that reads the current date from
    /// <paramref name="timeProvider"/>, or from the system clock when it is <c>null</c>.
    /// </summary>
    public static DateOnlySpecification<T> For(Expression<Func<T, DateOnly>> propertySelector, TimeProvider? timeProvider)
    {
        return new DateOnlySpecification<T>(propertySelector, timeProvider);
    }
}
