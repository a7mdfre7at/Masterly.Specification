namespace Masterly.Specification;

/// <summary>
/// The instant a specification's outcome for an object changes.
/// </summary>
public sealed class TimeChange
{
    internal TimeChange(DateTimeOffset at, bool becomesSatisfied)
    {
        At = at;
        BecomesSatisfied = becomesSatisfied;
    }

    /// <summary>
    /// Gets the first instant, to the tick, at which the new outcome holds.
    /// </summary>
    public DateTimeOffset At { get; }

    /// <summary>
    /// Gets a value indicating whether the object starts satisfying the specification at
    /// <see cref="At"/>; false when it stops.
    /// </summary>
    public bool BecomesSatisfied { get; }

    public override string ToString() =>
        TimelineInterval.Format(At) + (BecomesSatisfied ? ": becomes satisfied" : ": stops being satisfied");
}
