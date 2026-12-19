namespace Masterly.Specification;

/// <summary>
/// Specification builder for <see cref="DateOnly"/> properties.
/// </summary>
public class DateOnlySpecification<T>
{
    private readonly Expression<Func<T, DateOnly>> _propertySelector;
    private readonly TemporalClock _clock;

    public DateOnlySpecification(Expression<Func<T, DateOnly>> propertySelector)
        : this(propertySelector, null)
    {
    }

    /// <summary>
    /// Initializes a new instance that reads the current date from <paramref name="timeProvider"/>,
    /// or from the system clock when it is <c>null</c>.
    /// </summary>
    public DateOnlySpecification(Expression<Func<T, DateOnly>> propertySelector, TimeProvider? timeProvider)
    {
        _propertySelector = propertySelector ?? throw new ArgumentNullException(nameof(propertySelector));
        _clock = new TemporalClock(timeProvider);
    }

    /// <summary>
    /// Creates a specification where the date is before the specified date.
    /// </summary>
    public ISpecification<T> Before(DateOnly date)
    {
        return CreateComparison(Expression.LessThan, Expression.Constant(date));
    }

    /// <summary>
    /// Creates a specification where the date is after the specified date.
    /// </summary>
    public ISpecification<T> After(DateOnly date)
    {
        return CreateComparison(Expression.GreaterThan, Expression.Constant(date));
    }

    /// <summary>
    /// Creates a specification where the date is on or before the specified date.
    /// </summary>
    public ISpecification<T> OnOrBefore(DateOnly date)
    {
        return CreateComparison(Expression.LessThanOrEqual, Expression.Constant(date));
    }

    /// <summary>
    /// Creates a specification where the date is on or after the specified date.
    /// </summary>
    public ISpecification<T> OnOrAfter(DateOnly date)
    {
        return CreateComparison(Expression.GreaterThanOrEqual, Expression.Constant(date));
    }

    /// <summary>
    /// Creates a specification where the date is exactly the specified date.
    /// </summary>
    public ISpecification<T> On(DateOnly date)
    {
        return CreateComparison(Expression.Equal, Expression.Constant(date));
    }

    /// <summary>
    /// Creates a specification where the date is between two dates (inclusive).
    /// </summary>
    public ISpecification<T> Between(DateOnly start, DateOnly end)
    {
        return OnOrAfter(start).And(OnOrBefore(end));
    }

    /// <summary>
    /// Creates a specification where the date is the current local date.
    /// </summary>
    public ISpecification<T> Today()
    {
        return CreateComparison(Expression.Equal, _clock.Date());
    }

    /// <summary>
    /// Creates a specification where the date is before the current local date.
    /// </summary>
    public ISpecification<T> InThePast()
    {
        return CreateComparison(Expression.LessThan, _clock.Date());
    }

    /// <summary>
    /// Creates a specification where the date is after the current local date.
    /// </summary>
    public ISpecification<T> InTheFuture()
    {
        return CreateComparison(Expression.GreaterThan, _clock.Date());
    }

    /// <summary>
    /// Creates a specification where the date is in the specified year.
    /// </summary>
    public ISpecification<T> InYear(int year)
    {
        return Between(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
    }

    /// <summary>
    /// Creates a specification where the date is in the specified month of the specified year.
    /// </summary>
    public ISpecification<T> InMonth(int year, int month)
    {
        DateOnly start = new(year, month, 1);
        return Between(start, start.AddMonths(1).AddDays(-1));
    }

    /// <summary>
    /// Creates a specification where the date is on the specified day of the week.
    /// </summary>
    public ISpecification<T> OnDayOfWeek(DayOfWeek dayOfWeek)
    {
        MemberExpression dayOfWeekProperty = Expression.Property(_propertySelector.Body, nameof(DateOnly.DayOfWeek));
        BinaryExpression body = Expression.Equal(dayOfWeekProperty, Expression.Constant(dayOfWeek));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, _propertySelector.Parameters));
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

    private ISpecification<T> CreateComparison(
        Func<Expression, Expression, BinaryExpression> comparison, Expression value)
    {
        BinaryExpression body = comparison(_propertySelector.Body, value);
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(body, _propertySelector.Parameters));
    }
}
