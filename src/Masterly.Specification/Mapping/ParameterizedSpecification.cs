namespace Masterly.Specification;

/// <summary>
/// A specification template with one input that is supplied later, such as the current tenant, the
/// signed-in user or a threshold from configuration.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
/// <typeparam name="TParam">The type of the value the specification is bound to.</typeparam>
public sealed class ParameterizedSpecification<T, TParam>(Expression<Func<T, TParam, bool>> expression)
{
    /// <summary>
    /// Gets the two-parameter expression this template was created from.
    /// </summary>
    public Expression<Func<T, TParam, bool>> Expression { get; } = expression ?? throw new ArgumentNullException(nameof(expression));

    /// <summary>
    /// Produces a specification with the parameter fixed to <paramref name="value"/>. Query providers
    /// receive the value as a query parameter, not as a literal.
    /// </summary>
    public ISpecification<T> Bind(TParam value)
    {
        return Bind(CapturedValue<TParam>.Read(value));
    }

    /// <summary>
    /// Produces a specification that asks <paramref name="valueProvider"/> for the value every time it is
    /// evaluated or translated, so one long-lived instance always reflects the current value.
    /// </summary>
    public ISpecification<T> Bind(Func<TParam> valueProvider)
    {
        ArgumentNullException.ThrowIfNull(valueProvider);

        return Bind(LiveValue<TParam>.Read(valueProvider));
    }

    private ISpecification<T> Bind(Expression value)
    {
        Expression body = ExpressionParameterReplacer.Replace(Expression.Body, Expression.Parameters[1], value);

        return new ExpressionSpecification<T>(
            System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(body, Expression.Parameters[0]));
    }
}
