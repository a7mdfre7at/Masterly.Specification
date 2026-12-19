namespace Masterly.Specification;

/// <summary>
/// The score of one object, broken down by criterion.
/// </summary>
public sealed class ScoreResult
{
    internal ScoreResult(IReadOnlyList<ScoreContribution> contributions, double maxScore)
    {
        Contributions = contributions;
        MaxScore = maxScore;
        Score = contributions.Sum(static c => c.Points);
    }

    /// <summary>
    /// Gets the total score.
    /// </summary>
    public double Score { get; }

    /// <summary>
    /// Gets the highest score any object could reach.
    /// </summary>
    public double MaxScore { get; }

    /// <summary>
    /// Gets the score as a fraction of <see cref="MaxScore"/>; zero when no criterion has a positive weight.
    /// </summary>
    public double Ratio => MaxScore > 0d ? Score / MaxScore : 0d;

    /// <summary>
    /// Gets what each criterion contributed.
    /// </summary>
    public IReadOnlyList<ScoreContribution> Contributions { get; }
}
