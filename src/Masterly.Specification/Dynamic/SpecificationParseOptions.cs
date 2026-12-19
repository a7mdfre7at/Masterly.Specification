namespace Masterly.Specification;

/// <summary>
/// Controls how filters written as text or JSON are turned into specifications.
/// </summary>
public sealed class SpecificationParseOptions
{
    internal static readonly SpecificationParseOptions Default = new();

    /// <summary>
    /// Gets or sets a value indicating whether string comparisons ignore case. The comparison is done
    /// by lower-casing both sides, which query providers can translate.
    /// </summary>
    public bool IgnoreCase { get; set; }

    /// <summary>
    /// Gets or sets the member paths a filter may reference. When null, every public property and field
    /// is allowed. Set this when filters come from untrusted input.
    /// </summary>
    public ICollection<string>? AllowedFields { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a condition on a nested path such as <c>Address.City</c>
    /// first checks that <c>Address</c> is not null. Useful for in-memory evaluation; leave off when a
    /// query provider handles null navigation itself.
    /// </summary>
    public bool NullSafeNavigation { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether values are embedded so that query providers send them
    /// as parameters rather than literals. Defaults to true.
    /// </summary>
    public bool ParameterizeValues { get; set; } = true;
}
