namespace Masterly.Specification;

/// <summary>
/// Specification builder for DateTime properties.
/// </summary>
public class TemporalSpecification<T>
{
    private readonly Expression<Func<T, DateTime>> _propertySelector;
    private readonly TemporalClock _clock;

    public TemporalSpecification(Expression<Func<T, DateTime>> propertySelector)
        : this(propertySelector, null)
    {
    }

    /// <summary>
    /// Initializes a new instance that reads the current time from <paramref name="timeProvider"/>,
    /// or from the system clock when it is <c>null</c>.
    /// </summary>
    public TemporalSpecification(Expression<Func<T, DateTime>> propertySelector, TimeProvider? timeProvider)
    {
        _propertySelector = propertySelector ?? throw new ArgumentNullException(nameof(propertySelector));
        _clock = new TemporalClock(timeProvider);
    }

    /// <summary>
    /// Creates a specification where the date is before the specified date.
    /// </summary>
    public ISpecification<T> Before(DateTime date)
    {
        return CreateComparison(Expression.LessThan, date);
    }

    /// <summary>
    /// Creates a specification where the date is after the specified date.
    /// </summary>
    public ISpecification<T> After(DateTime date)
    {
        return CreateComparison(Expression.GreaterThan, date);
    }

    /// <summary>
    /// Creates a specification where the date is on or before the specified date.
    /// </summary>
    public ISpecification<T> OnOrBefore(DateTime date)
    {
        return CreateComparison(Expression.LessThanOrEqual, date);
    }

    /// <summary>
    /// Creates a specification where the date is on or after the specified date.
    /// </summary>
    public ISpecification<T> OnOrAfter(DateTime date)
    {
        return CreateComparison(Expression.GreaterThanOrEqual, date);
    }

    /// <summary>
    /// Creates a specification where the date is between two dates (inclusive).
    /// </summary>
    public ISpecification<T> Between(DateTime start, DateTime end)
    {
        return OnOrAfter(start).And(OnOrBefore(end));
    }

    /// <summary>
    /// Creates a specification where the date is within the specified timespan from now.
    /// </summary>
    public ISpecification<T> Within(TimeSpan timeSpan)
    {
        return CreateComparison(Expression.GreaterThanOrEqual, _clock.UtcNowPlus(timeSpan.Negate()))
            .And(CreateComparison(Expression.LessThanOrEqual, _clock.UtcNowPlus(timeSpan)));
    }

    /// <summary>
    /// Creates a specification where the date is in the past.
    /// </summary>
    public ISpecification<T> InThePast()
    {
        return CreateComparison(Expression.LessThan, _clock.UtcNow());
    }

    /// <summary>
    /// Creates a specification where the date is in the future.
    /// </summary>
    public ISpecification<T> InTheFuture()
    {
        return CreateComparison(Expression.GreaterThan, _clock.UtcNow());
    }

    /// <summary>
    /// Creates a specification where the date is today.
    /// </summary>
    public ISpecification<T> Today()
    {
        return CreateComparison(Expression.GreaterThanOrEqual, _clock.Today())
            .And(CreateComparison(Expression.LessThanOrEqual, _clock.EndOfToday()));
    }

    /// <summary>
    /// Creates a specification where the date is in the specified year.
    /// </summary>
    public ISpecification<T> InYear(int year)
    {
        DateTime start = new(year, 1, 1);
        DateTime end = start.AddYears(1).AddTicks(-1);
        return Between(start, end);
    }

    /// <summary>
    /// Creates a specification where the date is in the specified month of the specified year.
    /// </summary>
    public ISpecification<T> InMonth(int year, int month)
    {
        DateTime start = new(year, month, 1);
        DateTime end = start.AddMonths(1).AddTicks(-1);
        return Between(start, end);
    }

    /// <summary>
    /// Creates a specification where the date is on the specified day of the week.
    /// </summary>
    public ISpecification<T> OnDayOfWeek(DayOfWeek dayOfWeek)
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        MemberExpression dayOfWeekProperty = Expression.Property(_propertySelector.Body, nameof(DateTime.DayOfWeek));
        BinaryExpression body = Expression.Equal(dayOfWeekProperty, Expression.Constant(dayOfWeek));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    /// <summary>
    /// Creates a specification where the date is on a weekend.
    /// </summary>
    public ISpecification<T> OnWeekend()
    {
        return OnDayOfWeek(DayOfWeek.Saturday).Or(OnDayOfWeek(DayOfWeek.Sunday));
    }

    /// <summary>
    /// Creates a specification where the date is on a weekday.
    /// </summary>
    public ISpecification<T> OnWeekday()
    {
        return OnWeekend().Not();
    }

    /// <summary>
    /// Creates a specification where the date lies between <paramref name="days"/> days ago and now.
    /// Dates in the future are not included; this is <see cref="WithinLast"/> measured in days.
    /// </summary>
    public ISpecification<T> WithinLastDays(int days)
    {
        return WithinLast(TimeSpan.FromDays(days));
    }

    /// <summary>
    /// Creates a specification where the date is within the next N days.
    /// </summary>
    public ISpecification<T> WithinNextDays(int days)
    {
        return WithinNext(TimeSpan.FromDays(days));
    }

    /// <summary>
    /// Creates a specification where the date lies between <paramref name="duration"/> ago and now.
    /// </summary>
    public ISpecification<T> WithinLast(TimeSpan duration)
    {
        return CreateComparison(Expression.GreaterThan, _clock.UtcNowPlus(duration.Negate()))
            .And(CreateComparison(Expression.LessThanOrEqual, _clock.UtcNow()));
    }

    /// <summary>
    /// Creates a specification where the date lies between now and <paramref name="duration"/> from now.
    /// </summary>
    public ISpecification<T> WithinNext(TimeSpan duration)
    {
        return CreateComparison(Expression.GreaterThan, _clock.UtcNow())
            .And(CreateComparison(Expression.LessThan, _clock.UtcNowPlus(duration)));
    }

    /// <summary>
    /// Creates a specification where the date is more than <paramref name="age"/> in the past.
    /// </summary>
    public ISpecification<T> OlderThan(TimeSpan age)
    {
        return CreateComparison(Expression.LessThan, _clock.UtcNowPlus(age.Negate()));
    }

    /// <summary>
    /// Creates a specification where the time portion is between the specified times.
    /// </summary>
    public ISpecification<T> TimeBetween(TimeSpan start, TimeSpan end)
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        MemberExpression timeOfDayProperty = Expression.Property(_propertySelector.Body, nameof(DateTime.TimeOfDay));
        BinaryExpression startCheck = Expression.GreaterThanOrEqual(timeOfDayProperty, Expression.Constant(start));
        BinaryExpression endCheck = Expression.LessThanOrEqual(timeOfDayProperty, Expression.Constant(end));
        BinaryExpression body = Expression.AndAlso(startCheck, endCheck);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }

    private ISpecification<T> CreateComparison(
        Func<Expression, Expression, BinaryExpression> comparison, DateTime value)
    {
        return CreateComparison(comparison, Expression.Constant(value));
    }

    private ISpecification<T> CreateComparison(
        Func<Expression, Expression, BinaryExpression> comparison, Expression value)
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        BinaryExpression body = comparison(_propertySelector.Body, value);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, param));
    }
}
