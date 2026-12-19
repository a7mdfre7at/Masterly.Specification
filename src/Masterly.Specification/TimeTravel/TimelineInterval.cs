using System.Globalization;

namespace Masterly.Specification;

/// <summary>
/// A stretch of time, from <see cref="Start"/> inclusive to <see cref="End"/> exclusive, during which a
/// specification's outcome for an object does not change.
/// </summary>
public sealed class TimelineInterval
{
    internal TimelineInterval(DateTimeOffset start, DateTimeOffset end, bool isSatisfied)
    {
        Start = start;
        End = end;
        IsSatisfied = isSatisfied;
    }

    /// <summary>
    /// Gets the first instant of the interval.
    /// </summary>
    public DateTimeOffset Start { get; }

    /// <summary>
    /// Gets the instant the interval ends, which is not part of it.
    /// </summary>
    public DateTimeOffset End { get; }

    /// <summary>
    /// Gets a value indicating whether the specification is satisfied throughout the interval.
    /// </summary>
    public bool IsSatisfied { get; }

    /// <summary>
    /// Gets the length of the interval.
    /// </summary>
    public TimeSpan Duration => End - Start;

    public override string ToString() =>
        "[" + Format(Start) + ", " + Format(End) + ") " + (IsSatisfied ? "satisfied" : "not satisfied");

    internal static string Format(DateTimeOffset instant) => instant.ToString("O", CultureInfo.InvariantCulture);
}
