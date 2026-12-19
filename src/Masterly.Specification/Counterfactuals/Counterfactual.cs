namespace Masterly.Specification;

/// <summary>
/// A set of member changes that, applied together, gives an object the outcome that was asked for.
/// Every counterfactual is verified against the specification's expression before it is reported.
/// </summary>
public sealed class Counterfactual
{
    internal Counterfactual(IReadOnlyList<MemberChange> changes, IReadOnlyList<string> satisfies, IReadOnlyList<string> breaks)
    {
        Changes = changes;
        Satisfies = satisfies;
        Breaks = breaks;
    }

    /// <summary>
    /// Gets the changes, in the order the members appear in the specification.
    /// </summary>
    public IReadOnlyList<MemberChange> Changes { get; }

    /// <summary>
    /// Gets the conditions that the object fails now and would meet after the changes.
    /// </summary>
    public IReadOnlyList<string> Satisfies { get; }

    /// <summary>
    /// Gets the conditions that the object meets now and would fail after the changes: side effects
    /// that the specification tolerates, but that may matter to whoever acts on the suggestion.
    /// </summary>
    public IReadOnlyList<string> Breaks { get; }

    public override string ToString() => string.Join(", ", Changes);
}
