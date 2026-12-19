namespace Masterly.Specification;

/// <summary>
/// A scorecard threshold whose expression is being built, inside the builds of <see cref="Outer"/>.
/// </summary>
internal sealed class ThresholdBuild
{
    internal ThresholdBuild(object threshold, ThresholdBuild? outer)
    {
        Threshold = threshold;
        Outer = outer;
        Index = outer is null ? 0 : outer.Index + 1;
    }

    internal object Threshold { get; }

    internal ThresholdBuild? Outer { get; }

    /// <summary>How many builds enclose this one.</summary>
    internal int Index { get; }

    /// <summary>
    /// The lowest <see cref="Index"/> of a build this one left a criterion out for, or -1 when a criterion holds a
    /// threshold being evaluated. Below <see cref="Index"/>, what this build produces depends on the builds around it.
    /// </summary>
    internal int Reached { get; set; } = int.MaxValue;

    /// <summary>
    /// Whether a criterion of this build that holds <paramref name="threshold"/> is left out, because that threshold
    /// is being built here or around here. A threshold being evaluated is kept as a call, and makes this build depend
    /// on the evaluation.
    /// </summary>
    internal bool Closes(object threshold)
    {
        for (ThresholdBuild? build = this; build is not null; build = build.Outer)
        {
            if (build.Threshold.Equals(threshold))
            {
                Reached = Math.Min(Reached, build.Index);
                return true;
            }
        }

        if (ThresholdScope.IsEvaluating(threshold))
            Reached = -1;

        return false;
    }
}
