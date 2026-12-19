namespace Masterly.Specification;

/// <summary>
/// A specification that applies different specifications based on a condition.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class ConditionalSpecification<T> : Specification<T>
{
    private readonly Func<T, bool> _condition;
    private readonly ISpecification<T> _whenTrue;
    private readonly ISpecification<T> _whenFalse;
    private readonly bool _evaluatesOperands;

    public ConditionalSpecification(
        Func<T, bool> condition,
        ISpecification<T> whenTrue,
        ISpecification<T>? whenFalse = null)
    {
        _condition = condition ?? throw new ArgumentNullException(nameof(condition));
        _whenTrue = whenTrue ?? throw new ArgumentNullException(nameof(whenTrue));
        _whenFalse = whenFalse ?? new AnySpecification<T>();
        _evaluatesOperands = LibrarySpecification.EvaluatesOperandsOf(this);
    }

    public override bool IsSatisfiedBy(T obj)
    {
        // A subclass that overrides ToExpression() alone is evaluated as that says.
        if (!_evaluatesOperands)
            return base.IsSatisfiedBy(obj);

        // An else-if ladder is followed in a loop, so one of any length stays off the call stack.
        ConditionalSpecification<T> conditional = this;
        while (true)
        {
            ISpecification<T> branch = conditional._condition(obj) ? conditional._whenTrue : conditional._whenFalse;
            if (branch.GetType() != typeof(ConditionalSpecification<T>))
                return branch.IsSatisfiedBy(obj);

            conditional = (ConditionalSpecification<T>)branch;
        }
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        // Build conditional expression: condition ? whenTrue : whenFalse
        ParameterExpression param = Expression.Parameter(typeof(T), "x");

        // An else-if ladder nests conditionals in their branches. Building the nested ones from an explicit stack, in
        // place of calling their ToExpression(), keeps a ladder of any length off the call stack. Only the library's own
        // type is unwrapped: a subclass may override ToExpression().
        Dictionary<ConditionalSpecification<T>, Expression> bodies = new(ReferenceEqualityComparer.Instance);
        Stack<(ConditionalSpecification<T> Conditional, bool Expanded)> pending = new();
        pending.Push((this, false));
        while (pending.TryPop(out (ConditionalSpecification<T> Conditional, bool Expanded) frame))
        {
            ConditionalSpecification<T> conditional = frame.Conditional;
            if (bodies.ContainsKey(conditional))
                continue;

            if (!frame.Expanded)
            {
                pending.Push((conditional, true));
                foreach (ISpecification<T> branch in (ISpecification<T>[])[conditional._whenFalse, conditional._whenTrue])
                {
                    if (branch.GetType() == typeof(ConditionalSpecification<T>))
                        pending.Push(((ConditionalSpecification<T>)branch, false));
                }

                continue;
            }

            // For the condition, we invoke the compiled delegate
            InvocationExpression conditionInvoke = Expression.Invoke(Expression.Constant(conditional._condition), param);
            bodies[conditional] = Expression.Condition(conditionInvoke, Body(conditional._whenTrue), Body(conditional._whenFalse));
        }

        return Expression.Lambda<Func<T, bool>>(bodies[this], param);

        Expression Body(ISpecification<T> branch)
        {
            if (branch.GetType() == typeof(ConditionalSpecification<T>))
                return bodies[(ConditionalSpecification<T>)branch];

            // Rebind parameters
            Expression<Func<T, bool>> expression = branch.ToExpression();
            return ExpressionParameterReplacer.Replace(expression.Body, expression.Parameters[0], param);
        }
    }
}
