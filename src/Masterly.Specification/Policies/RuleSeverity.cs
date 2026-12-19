namespace Masterly.Specification;

/// <summary>
/// How serious it is when a policy rule is not met.
/// </summary>
public enum RuleSeverity
{
    /// <summary>The object does not satisfy the policy.</summary>
    Error,
    /// <summary>Reported, but the object still satisfies the policy.</summary>
    Warning,
    /// <summary>Informational only.</summary>
    Info
}
