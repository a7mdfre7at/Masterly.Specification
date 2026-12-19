namespace Masterly.Specification;

/// <summary>
/// The answer to "what would it take?": the smallest sets of member changes that give an object the
/// outcome that was asked for, best first.
/// </summary>
public sealed class CounterfactualResult
{
    internal CounterfactualResult(bool isAlreadyAchieved, IReadOnlyList<Counterfactual> alternatives, bool isExhaustive, int maxChanges)
    {
        IsAlreadyAchieved = isAlreadyAchieved;
        Alternatives = alternatives;
        IsExhaustive = isExhaustive;
        MaxChanges = maxChanges;
    }

    /// <summary>
    /// Gets a value indicating whether the object already has the outcome, so no change is needed.
    /// </summary>
    public bool IsAlreadyAchieved { get; }

    /// <summary>
    /// Gets the alternatives, fewest changes first and then the smallest changes. None of them is a
    /// superset of another: each one is minimal.
    /// </summary>
    public IReadOnlyList<Counterfactual> Alternatives { get; }

    /// <summary>
    /// Gets the best alternative, or null when there is none.
    /// </summary>
    public Counterfactual? Best => Alternatives.Count > 0 ? Alternatives[0] : null;

    /// <summary>
    /// Gets a value indicating whether the outcome is already there or can be reached.
    /// </summary>
    public bool IsAchievable => IsAlreadyAchieved || Alternatives.Count > 0;

    /// <summary>
    /// Gets a value indicating whether every combination of up to <see cref="MaxChanges"/> members was
    /// tried. False when the search stopped at its evaluation budget.
    /// </summary>
    public bool IsExhaustive { get; }

    /// <summary>
    /// Gets the largest number of members a single alternative was allowed to change.
    /// </summary>
    public int MaxChanges { get; }

    public override string ToString()
    {
        if (IsAlreadyAchieved)
            return "No change needed.";

        if (Alternatives.Count == 0)
        {
            string text = $"No change to at most {MaxChanges} member(s) achieves the outcome.";
            return IsExhaustive ? text : text + " The search stopped before trying every combination.";
        }

        return string.Join(Environment.NewLine, Alternatives.Select(static a => "- " + a));
    }
}
