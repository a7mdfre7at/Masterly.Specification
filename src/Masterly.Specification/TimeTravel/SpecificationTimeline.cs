namespace Masterly.Specification;

/// <summary>
/// A specification's outcome for one object over a window of time, as consecutive intervals that
/// alternate between satisfied and not satisfied.
/// </summary>
public sealed class SpecificationTimeline
{
    internal SpecificationTimeline(DateTimeOffset from, DateTimeOffset to, IReadOnlyList<TimelineInterval> intervals)
    {
        From = from;
        To = to;
        Intervals = intervals;
        Changes = [.. intervals.Skip(1).Select(static i => new TimeChange(i.Start, i.IsSatisfied))];
    }

    /// <summary>
    /// Gets the start of the window.
    /// </summary>
    public DateTimeOffset From { get; }

    /// <summary>
    /// Gets the end of the window, which is not part of it.
    /// </summary>
    public DateTimeOffset To { get; }

    /// <summary>
    /// Gets the intervals, in order. They cover the whole window and no two adjacent ones share an outcome.
    /// </summary>
    public IReadOnlyList<TimelineInterval> Intervals { get; }

    /// <summary>
    /// Gets the instants at which the outcome changes, in order.
    /// </summary>
    public IReadOnlyList<TimeChange> Changes { get; }

    /// <summary>
    /// Gets the intervals during which the specification is satisfied.
    /// </summary>
    public IEnumerable<TimelineInterval> SatisfiedIntervals => Intervals.Where(static i => i.IsSatisfied);

    /// <summary>
    /// Gets the total time within the window during which the specification is satisfied.
    /// </summary>
    public TimeSpan SatisfiedDuration => SatisfiedIntervals.Aggregate(TimeSpan.Zero, static (total, i) => total + i.Duration);

    /// <summary>
    /// Gets a value indicating whether the specification is satisfied throughout the window.
    /// </summary>
    public bool IsAlwaysSatisfied => Intervals is [{ IsSatisfied: true }];

    /// <summary>
    /// Gets a value indicating whether the specification is satisfied at no point of the window.
    /// </summary>
    public bool IsNeverSatisfied => Intervals is [{ IsSatisfied: false }];

    /// <summary>
    /// Determines whether the specification is satisfied at an instant of the window.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The instant is outside the window.</exception>
    public bool IsSatisfiedAt(DateTimeOffset instant)
    {
        if (instant < From || instant >= To)
            throw new ArgumentOutOfRangeException(nameof(instant), instant, "The instant is outside the timeline's window.");

        // The last interval ends at To, so only the others need their end checked.
        for (int i = 0; i < Intervals.Count - 1; i++)
        {
            if (instant < Intervals[i].End)
                return Intervals[i].IsSatisfied;
        }

        return Intervals[^1].IsSatisfied;
    }

    public override string ToString() => string.Join(Environment.NewLine, Intervals);
}
