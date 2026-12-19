using System.Runtime.CompilerServices;

namespace Masterly.Specification;

/// <summary>
/// Evaluates the specification of a scorecard criterion in memory.
/// </summary>
internal static class CriterionEvaluator
{
    // How deep the walk goes before it evaluates the rest as a whole. A fixed depth, rather than waiting for the stack to
    // run low, leaves the fallback (which may build and compile a long expression) almost the whole stack.
    private const int MaxWalkDepth = 256;

    /// <summary>
    /// Evaluates a criterion as its <see cref="ISpecification{T}.IsSatisfiedBy"/> does. The library's <c>And</c>,
    /// <c>Or</c> and <c>Not</c> are evaluated through their operands when they hold a threshold, so the threshold is
    /// evaluated in memory instead of being rebuilt as an expression (and compared with the compiled one) every time.
    /// </summary>
    internal static bool Satisfies<T>(ISpecification<T> specification, T obj)
    {
        return HoldsThreshold(specification) ? SatisfiesThrough(specification, obj) : specification.IsSatisfiedBy(obj);
    }

    /// <summary>
    /// Evaluates a threshold, or an <c>And</c>, <c>Or</c> or <c>Not</c> that holds one, through its operands. An
    /// operand that holds none is evaluated as a whole; the left one is not searched when the right one holds none.
    /// </summary>
    private static bool SatisfiesThrough<T>(ISpecification<T> specification, T obj, int depth = 0)
    {
        if (specification is ThresholdSpecification<T> || depth >= MaxWalkDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            return specification.IsSatisfiedBy(obj);

        if (specification is NotSpecification<T> not)
            return !SatisfiesThrough(not.Inner, obj, depth + 1);

        CompositeSpecification<T> composite = (CompositeSpecification<T>)specification;
        bool rightHolds = HoldsThreshold(composite.Right);
        bool left = !rightHolds || HoldsThreshold(composite.Left) ? SatisfiesThrough(composite.Left, obj, depth + 1) : composite.Left.IsSatisfiedBy(obj);

        // And stops at a false operand, Or at a true one.
        if (left != (composite is AndSpecification<T>))
            return left;

        return rightHolds ? SatisfiesThrough(composite.Right, obj, depth + 1) : composite.Right.IsSatisfiedBy(obj);
    }

    /// <summary>Whether a specification is a threshold, or reaches one through the library's own <c>And</c>, <c>Or</c> and <c>Not</c> alone.</summary>
    private static bool HoldsThreshold<T>(ISpecification<T> specification)
    {
        if (specification is ThresholdSpecification<T>)
            return true;

        if (specification is not (CompositeSpecification<T> or NotSpecification<T>))
            return false;

        Stack<ISpecification<T>> pending = new([specification]);

        while (pending.TryPop(out ISpecification<T>? current))
        {
            if (current is ThresholdSpecification<T>)
                return true;

            if (current is CompositeSpecification<T> composite && (composite.GetType() == typeof(AndSpecification<T>) || composite.GetType() == typeof(OrSpecification<T>)))
            {
                pending.Push(composite.Right);
                pending.Push(composite.Left);
            }
            else if (current.GetType() == typeof(NotSpecification<T>))
            {
                pending.Push(((NotSpecification<T>)current).Inner);
            }
        }

        return false;
    }
}
