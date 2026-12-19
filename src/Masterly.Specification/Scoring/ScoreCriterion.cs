namespace Masterly.Specification;

/// <summary>
/// One weighted criterion of a <see cref="Scorecard{T}"/>.
/// </summary>
public sealed class ScoreCriterion<T>
{
    internal ScoreCriterion(ISpecification<T> specification, double weight, string name)
    {
        Specification = specification;
        Weight = weight;
        Name = name;
    }

    /// <summary>
    /// Gets the specification that earns the weight when satisfied.
    /// </summary>
    public ISpecification<T> Specification { get; }

    /// <summary>
    /// Gets the points added to the score when the specification is satisfied. May be negative.
    /// </summary>
    public double Weight { get; }

    /// <summary>
    /// Gets the name of the criterion.
    /// </summary>
    public string Name { get; }
}
