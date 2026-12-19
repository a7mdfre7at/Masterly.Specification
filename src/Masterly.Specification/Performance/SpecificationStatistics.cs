namespace Masterly.Specification;

/// <summary>
/// Running totals for an <see cref="InstrumentedSpecification{T}"/>. Safe to read while the
/// specification is being evaluated on other threads.
/// </summary>
/// <remarks>
/// Every counter is updated and read under one lock, so values derived from several counters
/// (<see cref="Unsatisfied"/>, <see cref="SatisfactionRate"/>, <see cref="AverageTime"/>,
/// <see cref="ToString"/>) always come from the same moment.
/// </remarks>
public sealed class SpecificationStatistics
{
#if NET9_0_OR_GREATER
    private readonly Lock _gate = new();
#else
    private readonly object _gate = new();
#endif

    private long _evaluations;
    private long _satisfied;
    private long _failures;
    private long _elapsedTicks;

    /// <summary>
    /// Gets the number of completed evaluations, excluding those that threw.
    /// </summary>
    public long Evaluations => Snapshot().Evaluations;

    /// <summary>
    /// Gets the number of evaluations that were satisfied.
    /// </summary>
    public long Satisfied => Snapshot().Satisfied;

    /// <summary>
    /// Gets the number of evaluations that were not satisfied.
    /// </summary>
    public long Unsatisfied
    {
        get
        {
            Counters counters = Snapshot();
            return counters.Evaluations - counters.Satisfied;
        }
    }

    /// <summary>
    /// Gets the number of evaluations that threw an exception.
    /// </summary>
    public long Failures => Snapshot().Failures;

    /// <summary>
    /// Gets the fraction of evaluations that were satisfied, from 0 to 1; zero before the first evaluation.
    /// </summary>
    public double SatisfactionRate => Snapshot().SatisfactionRate;

    /// <summary>
    /// Gets the total time spent evaluating.
    /// </summary>
    public TimeSpan TotalTime => TimeSpan.FromTicks(Snapshot().ElapsedTicks);

    /// <summary>
    /// Gets the mean time per evaluation; zero before the first evaluation.
    /// </summary>
    public TimeSpan AverageTime => Snapshot().AverageTime;

    /// <summary>
    /// Sets every counter back to zero.
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            _evaluations = 0;
            _satisfied = 0;
            _failures = 0;
            _elapsedTicks = 0;
        }
    }

    public override string ToString()
    {
        Counters counters = Snapshot();

        return $"{counters.Evaluations} evaluations, {counters.Satisfied} satisfied ({counters.SatisfactionRate:P1}), "
            + $"{counters.Failures} failed, average {counters.AverageTime.TotalMilliseconds:0.####} ms";
    }

    internal void Record(bool satisfied, TimeSpan elapsed)
    {
        lock (_gate)
        {
            _evaluations++;
            _elapsedTicks += elapsed.Ticks;

            if (satisfied)
                _satisfied++;
        }
    }

    internal void RecordFailure()
    {
        lock (_gate)
            _failures++;
    }

    private Counters Snapshot()
    {
        lock (_gate)
            return new Counters(_evaluations, _satisfied, _failures, _elapsedTicks);
    }

    private readonly record struct Counters(long Evaluations, long Satisfied, long Failures, long ElapsedTicks)
    {
        public double SatisfactionRate => Evaluations == 0 ? 0d : Satisfied / (double)Evaluations;

        public TimeSpan AverageTime => Evaluations == 0 ? TimeSpan.Zero : TimeSpan.FromTicks(ElapsedTicks / Evaluations);
    }
}
