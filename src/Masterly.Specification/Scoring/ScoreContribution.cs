namespace Masterly.Specification;

/// <summary>
/// The contribution of one criterion to the score of a particular object.
/// </summary>
public sealed class ScoreContribution
{
    internal ScoreContribution(string name, double weight, bool isSatisfied)
    {
        Name = name;
        Weight = weight;
        IsSatisfied = isSatisfied;
    }

    /// <summary>
    /// Gets the name of the criterion.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the weight of the criterion.
    /// </summary>
    public double Weight { get; }

    /// <summary>
    /// Gets a value indicating whether the object satisfied the criterion.
    /// </summary>
    public bool IsSatisfied { get; }

    /// <summary>
    /// Gets the points this criterion added to the score: its weight when satisfied, otherwise zero.
    /// </summary>
    public double Points => IsSatisfied ? Weight : 0d;
}
