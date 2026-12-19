namespace Masterly.Specification;

/// <summary>
/// A rule that an object did not meet.
/// </summary>
public sealed class PolicyViolation
{
    internal PolicyViolation(string? ruleName, string? code, string message, RuleSeverity severity)
    {
        RuleName = ruleName;
        Code = code;
        Message = message;
        Severity = severity;
    }

    /// <summary>
    /// Gets the name of the rule that was broken, if it has one.
    /// </summary>
    public string? RuleName { get; }

    /// <summary>
    /// Gets the code of the rule that was broken, if it has one.
    /// </summary>
    public string? Code { get; }

    /// <summary>
    /// Gets the message describing the violation.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Gets the severity of the violation.
    /// </summary>
    public RuleSeverity Severity { get; }

    public override string ToString()
    {
        return Code is null ? $"[{Severity}] {Message}" : $"[{Severity}] {Code}: {Message}";
    }
}
