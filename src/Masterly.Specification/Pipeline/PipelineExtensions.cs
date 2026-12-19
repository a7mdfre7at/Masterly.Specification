namespace Masterly.Specification;

/// <summary>
/// Extension methods for specification pipelines and conditional specifications.
/// </summary>
public static class PipelineExtensions
{
    /// <summary>
    /// Applies an additional specification only when the condition is met.
    /// </summary>
    public static ConditionalSpecificationBuilder<T> When<T>(
        this ISpecification<T> specification,
        Func<T, bool> condition,
        ISpecification<T> thenSpec)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(thenSpec);

        return new ConditionalSpecificationBuilder<T>(specification, condition, thenSpec);
    }

    /// <summary>
    /// Applies an additional specification only when the condition is met (starting fresh).
    /// </summary>
    public static ConditionalSpecificationBuilder<T> When<T>(
        Func<T, bool> condition,
        ISpecification<T> thenSpec)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(thenSpec);

        return new ConditionalSpecificationBuilder<T>(null, condition, thenSpec);
    }

    /// <summary>
    /// Applies the specification only when a boolean condition is true, otherwise passes.
    /// </summary>
    public static ISpecification<T> OnlyWhen<T>(
        this ISpecification<T> specification,
        bool condition)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return condition ? specification : new AnySpecification<T>();
    }

    /// <summary>
    /// Applies the specification only while <paramref name="condition"/> returns true, otherwise passes.
    /// </summary>
    /// <remarks>
    /// The condition is read each time the result is evaluated or its expression is requested, so one
    /// specification can follow a setting that changes at run time.
    /// </remarks>
    public static ISpecification<T> OnlyWhen<T>(
        this ISpecification<T> specification,
        Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(condition);

        return new DeferredConditionSpecification<T>(specification, condition, true);
    }

    /// <summary>
    /// Skips this specification when the condition is true.
    /// </summary>
    public static ISpecification<T> SkipWhen<T>(
        this ISpecification<T> specification,
        bool condition)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return condition ? new AnySpecification<T>() : specification;
    }

    /// <summary>
    /// Skips this specification while <paramref name="condition"/> returns true, otherwise applies it.
    /// </summary>
    /// <remarks>
    /// The condition is read each time the result is evaluated or its expression is requested.
    /// </remarks>
    public static ISpecification<T> SkipWhen<T>(
        this ISpecification<T> specification,
        Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(condition);

        return new DeferredConditionSpecification<T>(specification, condition, false);
    }

    /// <summary>
    /// Combines specifications with short-circuit OR logic.
    /// If the first specification passes, the second is not evaluated.
    /// </summary>
    public static ISpecification<T> OrElse<T>(
        this ISpecification<T> first,
        Func<ISpecification<T>> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return new LazyOrSpecification<T>(first, second);
    }

    /// <summary>
    /// Combines specifications with short-circuit AND logic.
    /// If the first specification fails, the second is not evaluated.
    /// </summary>
    public static ISpecification<T> AndThen<T>(
        this ISpecification<T> first,
        Func<ISpecification<T>> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return new LazyAndSpecification<T>(first, second);
    }

    /// <summary>
    /// Converts a specification to an optional specification that can be null.
    /// When null, the specification passes.
    /// </summary>
    public static ISpecification<T> AsOptional<T>(this ISpecification<T>? specification)
    {
        return specification ?? new AnySpecification<T>();
    }

    /// <summary>
    /// Chains multiple specifications together, applying them in sequence.
    /// </summary>
    public static ISpecification<T> Chain<T>(
        this ISpecification<T> first,
        params ISpecification<T>[] others)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(others);

        ISpecification<T> result = first;
        foreach (ISpecification<T> spec in others)
        {
            result = result.And(spec);
        }
        return result;
    }
}
