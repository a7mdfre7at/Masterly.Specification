namespace Masterly.Specification;

/// <summary>
/// The scorecard thresholds being built and evaluated on the current thread, shared by every
/// <see cref="Scorecard{T}"/> whatever its type argument, so a cycle through scorecards of different entity types
/// is cut where it closes.
/// </summary>
/// <remarks>
/// A build is about the rows of the expression being built, not about any object: it is <see cref="Build"/>, and an
/// evaluation (a threshold's <c>IsSatisfiedBy</c>, or the guard of a criterion in its expression) starts without one.
/// While a threshold is being built, probed or evaluated, asking it for its expression returns a call to its
/// <c>IsSatisfiedBy</c>: code that evaluates that expression gets the same answer as anywhere else (or, for the
/// object being evaluated, leaves out the criterion that asked again), and the threshold that embeds it in its own
/// expression leaves the criterion out.
/// </remarks>
internal static class ThresholdScope
{
    [ThreadStatic]
    private static List<(object Threshold, object? Obj, int Depth)>? t_evaluating;

    /// <summary>The innermost threshold whose expression is being built, or <see langword="null"/>.</summary>
    [ThreadStatic]
    internal static ThresholdBuild? Build;

    /// <summary>Whether a criterion's expression is being built only to see which thresholds it holds.</summary>
    [ThreadStatic]
    internal static bool Probing;

    /// <summary>The thresholds being evaluated, outermost first, with the object and the memoization depth.</summary>
    internal static List<(object Threshold, object? Obj, int Depth)> Evaluating => t_evaluating ??= [];

    /// <summary>Whether <paramref name="threshold"/> is being evaluated, for any object.</summary>
    internal static bool IsEvaluating(object threshold)
    {
        foreach ((object Threshold, object? Obj, int Depth) entry in Evaluating)
        {
            if (entry.Threshold.Equals(threshold))
                return true;
        }

        return false;
    }
}
