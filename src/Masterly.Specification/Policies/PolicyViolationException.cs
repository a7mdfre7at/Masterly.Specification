namespace Masterly.Specification;

/// <summary>
/// Thrown when an object is required to satisfy a policy and does not.
/// </summary>
public class PolicyViolationException(PolicyResult result)
    : SpecificationNotSatisfiedException(result.ToString(), result.Errors.Select(static e => e.Message).ToList())
{
    /// <summary>
    /// Gets the full evaluation result, including warnings.
    /// </summary>
    public PolicyResult Result { get; } = result;
}
