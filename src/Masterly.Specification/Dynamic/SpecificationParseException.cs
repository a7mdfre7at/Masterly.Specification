namespace Masterly.Specification;

/// <summary>
/// Thrown when a filter cannot be parsed or cannot be applied to the target type.
/// </summary>
public class SpecificationParseException : FormatException
{
    public SpecificationParseException(string message)
        : base(message)
    {
    }

    public SpecificationParseException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SpecificationParseException(string message, int position)
        : base(message + " (at position " + position + ")")
    {
        Position = position;
    }

    /// <summary>
    /// Gets the zero-based character position in the filter text where parsing failed, when known.
    /// </summary>
    public int? Position { get; }
}
