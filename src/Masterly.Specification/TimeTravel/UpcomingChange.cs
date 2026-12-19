namespace Masterly.Specification;

/// <summary>
/// An item whose outcome for a specification will change soon, and when.
/// </summary>
public sealed class UpcomingChange<T>
{
    internal UpcomingChange(T item, TimeChange change)
    {
        Item = item;
        Change = change;
    }

    /// <summary>
    /// Gets the item.
    /// </summary>
    public T Item { get; }

    /// <summary>
    /// Gets the next change of the item's outcome.
    /// </summary>
    public TimeChange Change { get; }

    public override string ToString() => $"{Item}: {Change}";
}
