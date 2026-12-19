namespace Masterly.Specification;

/// <summary>
/// Specification builder for DateTimeOffset properties.
/// </summary>
public class DateTimeOffsetSpecification<T>
{
    private readonly Expression<Func<T, DateTimeOffset>> _propertySelector;
    private readonly TemporalClock _clock;

    public DateTimeOffsetSpecification(Expression<Func<T, DateTimeOffset>> propertySelector)
        : this(propertySelector, null)
    {
    }

    /// <summary>
    /// Initializes a new instance that reads the current time from <paramref name="timeProvider"/>,
    /// or from the system clock when it is <c>null</c>.
    /// </summary>
    public DateTimeOffsetSpecification(Expression<Func<T, DateTimeOffset>> propertySelector, TimeProvider? timeProvider)
    {
        _propertySelector = propertySelector ?? throw new ArgumentNullException(nameof(propertySelector));
        _clock = new TemporalClock(timeProvider);
    }

    /// <summary>
    /// Creates a specification where the date is before the specified date.
    /// </summary>
    public ISpecification<T> Before(DateTimeOffset date)
    {
        return CreateComparison(Expression.LessThan, date);
    }

    /// <summary>
    /// Creates a specification where the date is after the specified date.
    /// </summary>
    public ISpecification<T> After(DateTimeOffset date)
    {
        return CreateComparison(Expression.GreaterThan, date);
    }

    /// <summary>
    /// Creates a specification where the date is between two dates (inclusive).
    /// </summary>
    public ISpecification<T> Between(DateTimeOffset start, DateTimeOffset end)
    {
        ISpecification<T> afterStart = CreateComparison(Expression.GreaterThanOrEqual, start);
        ISpecification<T> beforeEnd = CreateComparison(Expression.LessThanOrEqual, end);
        return afterStart.And(beforeEnd);
    }

    /// <summary>
    /// Creates a specification where the instant is in the past.
    /// </summary>
    public ISpecification<T> InThePast()
    {
        return CreateComparison(Expression.LessThan, _clock.Now());
    }

    /// <summary>
    /// Creates a specification where the instant is in the future.
    /// </summary>
    public ISpecification<T> InTheFuture()
    {
        return CreateComparison(Expression.GreaterThan, _clock.Now());
    }

    /// <summary>
    /// Creates a specification where the instant lies between <paramref name="duration"/> ago and now.
    /// </summary>
    public ISpecification<T> WithinLast(TimeSpan duration)
    {
        return CreateComparison(Expression.GreaterThan, _clock.NowPlus(duration.Negate()))
            .And(CreateComparison(Expression.LessThanOrEqual, _clock.Now()));
    }

    /// <summary>
    /// Creates a specification where the instant lies between now and <paramref name="duration"/> from now.
    /// </summary>
    public ISpecification<T> WithinNext(TimeSpan duration)
    {
        return CreateComparison(Expression.GreaterThan, _clock.Now())
            .And(CreateComparison(Expression.LessThan, _clock.NowPlus(duration)));
    }

    /// <summary>
    /// Creates a specification where the instant is more than <paramref name="age"/> in the past.
    /// </summary>
    public ISpecification<T> OlderThan(TimeSpan age)
    {
        return CreateComparison(Expression.LessThan, _clock.NowPlus(age.Negate()));
    }

    private ISpecification<T> CreateComparison(
        Func<Expression, Expression, BinaryExpression> comparison, DateTimeOffset value)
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
