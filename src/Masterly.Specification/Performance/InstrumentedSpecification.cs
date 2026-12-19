using System.Diagnostics;

namespace Masterly.Specification;

/// <summary>
/// Wraps a specification and counts how often it is evaluated in memory, how often it is satisfied
/// and how long it takes. Queries built from <see cref="ToExpression"/> run in the provider and are
/// not counted.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public sealed class InstrumentedSpecification<T> : Specification<T>, ISpecificationWrapper<T>
{
    private readonly ISpecification<T> _inner;
    private readonly Action<T, bool, TimeSpan>? _onEvaluated;

    public InstrumentedSpecification(ISpecification<T> specification, Action<T, bool, TimeSpan>? onEvaluated = null)
    {
        _inner = specification ?? throw new ArgumentNullException(nameof(specification));
        _onEvaluated = onEvaluated;
    }

    /// <summary>
    /// Gets the counters collected so far.
    /// </summary>
    public SpecificationStatistics Statistics { get; } = new();

    ISpecification<T> ISpecificationWrapper<T>.Inner => _inner;

    public override bool IsSatisfiedBy(T obj)
    {
        long started = Stopwatch.GetTimestamp();
        bool satisfied;

        try
        {
            satisfied = _inner.IsSatisfiedBy(obj);
        }
        catch
        {
            Statistics.RecordFailure();
            throw;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
        Statistics.Record(satisfied, elapsed);
        _onEvaluated?.Invoke(obj, satisfied, elapsed);

        return satisfied;
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        return _inner.ToExpression();
    }
}
