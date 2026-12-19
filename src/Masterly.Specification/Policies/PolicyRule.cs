namespace Masterly.Specification;

/// <summary>
/// One rule of a <see cref="Policy{T}"/>: a specification together with what to report when it is not met.
/// </summary>
public sealed class PolicyRule<T>
{
    internal PolicyRule(ISpecification<T> specification, string? name, string? code, string message, RuleSeverity severity)
    {
        Specification = specification;
        Name = name;
        Code = code;
        Message = message;
        Severity = severity;
    }

    /// <summary>
    /// Gets the specification the object must satisfy.
    /// </summary>
    public ISpecification<T> Specification { get; }

    /// <summary>
    /// Gets the name of the rule, taken from a named specification when one was supplied.
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Gets the machine-readable code of the rule.
    /// </summary>
    public string? Code { get; }

    /// <summary>
    /// Gets the message reported when the rule is not met.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Gets the severity of a violation of this rule.
    /// </summary>
    public RuleSeverity Severity { get; }
}
