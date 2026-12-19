namespace Masterly.Specification;

/// <summary>
/// An include given as a dot-separated navigation path, for example <c>Orders.Items</c>.
/// </summary>
public sealed class StringInclude : IncludeDescriptor
{
    internal StringInclude(string path)
    {
        Path = path;
    }

    /// <inheritdoc />
    public override string Path { get; }
}
