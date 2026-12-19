namespace Masterly.Specification;

/// <summary>
/// Describes one sort key of a <see cref="QuerySpecification{T}"/>.
/// </summary>
public sealed class SortDescriptor
{
    internal SortDescriptor(LambdaExpression keySelector, bool descending)
    {
        KeySelector = keySelector;
        Descending = descending;
    }

    /// <summary>
    /// Gets the expression that selects the sort key.
    /// </summary>
    public LambdaExpression KeySelector { get; }

    /// <summary>
    /// Gets a value indicating whether the sort is descending.
    /// </summary>
    public bool Descending { get; }

    /// <inheritdoc />
    public override string ToString() => $"{ExpressionFormatter.Format(KeySelector)}{(Descending ? " DESC" : "")}";
}
