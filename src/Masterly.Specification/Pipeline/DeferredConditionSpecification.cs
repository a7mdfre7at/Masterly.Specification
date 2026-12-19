namespace Masterly.Specification;

/// <summary>
/// Applies a specification only while a condition holds. The condition is read each time the
/// specification is evaluated or its expression is requested, not when it is composed.
/// </summary>
internal sealed class DeferredConditionSpecification<T> : Specification<T>
{
    private static readonly Expression<Func<T, bool>> Everything = static _ => true;

    private readonly ISpecification<T> _specification;
    private readonly Func<bool> _condition;
    private readonly bool _applyWhen;

    internal DeferredConditionSpecification(ISpecification<T> specification, Func<bool> condition, bool applyWhen)
    {
        _specification = specification;
        _condition = condition;
        _applyWhen = applyWhen;
    }

    // OnlyWhen(...).OnlyWhen(...) nests. Following the chain in a loop keeps one of any length off the call stack.
    public override bool IsSatisfiedBy(T obj)
    {
        ISpecification<T> current = this;
        while (current is DeferredConditionSpecification<T> deferred)
        {
            if (deferred._condition() != deferred._applyWhen)
                return true;

            current = deferred._specification;
        }

        return current.IsSatisfiedBy(obj);
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        ISpecification<T> current = this;
        while (current is DeferredConditionSpecification<T> deferred)
        {
            if (deferred._condition() != deferred._applyWhen)
                return Everything;

            current = deferred._specification;
        }

        return current.ToExpression();
    }
}
