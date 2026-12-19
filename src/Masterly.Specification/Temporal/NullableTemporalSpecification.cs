namespace Masterly.Specification;

/// <summary>
/// Specification builder for nullable DateTime properties.
/// </summary>
public class NullableTemporalSpecification<T>
{
    private readonly Expression<Func<T, DateTime?>> _propertySelector;
    private readonly TimeProvider? _timeProvider;

    public NullableTemporalSpecification(Expression<Func<T, DateTime?>> propertySelector)
        : this(propertySelector, null)
    {
    }

    /// <summary>
    /// Initializes a new instance that reads the current time from <paramref name="timeProvider"/>,
    /// or from the system clock when it is <c>null</c>.
    /// </summary>
    public NullableTemporalSpecification(Expression<Func<T, DateTime?>> propertySelector, TimeProvider? timeProvider)
    {
        _propertySelector = propertySelector ?? throw new ArgumentNullException(nameof(propertySelector));
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Creates a specification where the date has a value.
    /// </summary>
    public ISpecification<T> HasValue()
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        MemberExpression hasValueProperty = Expression.Property(_propertySelector.Body, nameof(Nullable<>.HasValue));
        return new ExpressionSpecification<T>(Expression.Lambda<Func<T, bool>>(hasValueProperty, param));
    }

    /// <summary>
    /// Creates a specification where the date has no value (is null).
    /// </summary>
    public ISpecification<T> IsNull()
    {
        return HasValue().Not();
    }

    /// <summary>
    /// Creates a specification where the date has a value and satisfies the inner specification.
    /// </summary>
    public ISpecification<T> HasValueAnd(Func<TemporalSpecification<T>, ISpecification<T>> configure)
    {
        ParameterExpression param = _propertySelector.Parameters[0];
        MemberExpression valueProperty = Expression.Property(_propertySelector.Body, nameof(Nullable<>.Value));
        Expression<Func<T, DateTime>> innerSelector = Expression.Lambda<Func<T, DateTime>>(valueProperty, param);
        ISpecification<T> innerSpec = configure(new TemporalSpecification<T>(innerSelector, _timeProvider));
        return HasValue().And(innerSpec);
    }
}
