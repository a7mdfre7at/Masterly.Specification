namespace Masterly.Specification;

/// <summary>
/// Related data that a <see cref="QuerySpecification{T}"/> asks the provider to load with each item.
/// It is either an <see cref="ExpressionInclude"/> or a <see cref="StringInclude"/>.
/// </summary>
public closed class IncludeDescriptor
{
    private protected IncludeDescriptor()
    {
    }

    /// <summary>
    /// Gets the navigation path as dot-separated member names, for example <c>Orders.Items</c>.
    /// </summary>
    public abstract string Path { get; }

    /// <inheritdoc />
    public sealed override string ToString() => Path;
}
