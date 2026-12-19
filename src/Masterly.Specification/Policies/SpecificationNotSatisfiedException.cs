namespace Masterly.Specification;

/// <summary>
/// Thrown when an object is required to satisfy a specification and does not.
/// </summary>
public class SpecificationNotSatisfiedException(string message, IReadOnlyList<string>? reasons) : Exception(message)
{
    /// <summary>
    /// Gets one sentence per condition that caused the failure.
    /// </summary>
    public IReadOnlyList<string> Reasons { get; } = reasons ?? [];
}
