namespace Masterly.Specification;

/// <summary>
/// One row of a truth table: an assignment of true or false to each condition and the resulting outcome.
/// </summary>
public sealed class TruthTableRow
{
    internal TruthTableRow(IReadOnlyList<bool> values, bool result)
    {
        Values = values;
        Result = result;
    }

    /// <summary>
    /// Gets the value assigned to each condition, in the order of <see cref="SpecificationAnalysis.Conditions"/>.
    /// </summary>
    public IReadOnlyList<bool> Values { get; }

    /// <summary>
    /// Gets the outcome of the specification under this assignment.
    /// </summary>
    public bool Result { get; }
}
