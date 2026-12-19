namespace Masterly.Specification;

/// <summary>
/// Extension methods for specification performance optimization.
/// </summary>
public static class PerformanceExtensions
{
    /// <summary>
    /// Wraps the specification in a cached version for improved performance when
    /// evaluating the same specification multiple times.
    /// </summary>
    public static CachedSpecification<T> Cached<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification is CachedSpecification<T> cached)
            return cached;

        return new CachedSpecification<T>(specification);
    }

    /// <summary>
    /// Compiles the specification to a delegate for maximum performance.
    /// Use this when you need to evaluate the specification many times on different objects.
    /// </summary>
    public static Func<T, bool> Compile<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return StackGuard.Compile(specification.ToExpression());
    }

    /// <summary>
    /// Wraps the specification so that every in-memory evaluation is counted and timed.
    /// Read the totals from <see cref="InstrumentedSpecification{T}.Statistics"/>.
    /// </summary>
    /// <param name="specification">The specification to observe.</param>
    /// <param name="onEvaluated">Optional callback receiving the object, the outcome and the time taken.</param>
    public static InstrumentedSpecification<T> Instrumented<T>(this ISpecification<T> specification,
        Action<T, bool, TimeSpan>? onEvaluated = null)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return new InstrumentedSpecification<T>(specification, onEvaluated);
    }

    /// <summary>
    /// Creates a memoized version of the specification that caches results by object.
    /// Useful when the same objects are evaluated multiple times.
    /// </summary>
    public static ISpecification<T> Memoized<T>(this ISpecification<T> specification)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(specification);

        return new MemoizedSpecification<T>(specification);
    }
}
