namespace Masterly.Specification;

/// <summary>
/// An item that fails a specification but would satisfy it after a few member changes.
/// </summary>
public sealed class NearMiss<T>
{
    internal NearMiss(T item, CounterfactualResult result)
    {
        Item = item;
        Result = result;
    }

    /// <summary>
    /// Gets the item.
    /// </summary>
    public T Item { get; }

    /// <summary>
    /// Gets every way the item could come to satisfy the specification.
    /// </summary>
    public CounterfactualResult Result { get; }

    /// <summary>
    /// Gets the best way the item could come to satisfy the specification.
    /// </summary>
    public Counterfactual Best => Result.Best!;

    public override string ToString() => $"{Item}: {Best}";
}
