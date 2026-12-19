namespace Masterly.Specification;

/// <summary>
/// The outcome of checking an object against a <see cref="Policy{T}"/>.
/// </summary>
public sealed class PolicyResult
{
    internal PolicyResult(string? policyName, IReadOnlyList<PolicyViolation> violations)
    {
        PolicyName = policyName;
        Violations = violations;
    }

    /// <summary>
    /// Gets the name of the policy that was evaluated.
    /// </summary>
    public string? PolicyName { get; }

    /// <summary>
    /// Gets every rule the object did not meet, of any severity, in rule order.
    /// </summary>
    public IReadOnlyList<PolicyViolation> Violations { get; }

    /// <summary>
    /// Gets the violations that make the object fail the policy.
    /// </summary>
    public IEnumerable<PolicyViolation> Errors => Violations.Where(static v => v.Severity == RuleSeverity.Error);

    /// <summary>
    /// Gets the violations reported as warnings.
    /// </summary>
    public IEnumerable<PolicyViolation> Warnings => Violations.Where(static v => v.Severity == RuleSeverity.Warning);

    /// <summary>
    /// Gets the violations of informational rules.
    /// </summary>
    public IEnumerable<PolicyViolation> Notices => Violations.Where(static v => v.Severity == RuleSeverity.Info);

    /// <summary>
    /// Gets a value indicating whether the object satisfies the policy, meaning it broke no rule of
    /// <see cref="RuleSeverity.Error"/> severity.
    /// </summary>
    public bool IsSatisfied => !Errors.Any();

    /// <summary>
    /// Throws when the object does not satisfy the policy.
    /// </summary>
    /// <exception cref="PolicyViolationException">At least one error-severity rule was broken.</exception>
    public void ThrowIfFailed()
    {
        if (!IsSatisfied)
            throw new PolicyViolationException(this);
    }

    public override string ToString()
    {
        string title = PolicyName is null ? "Policy" : "Policy '" + PolicyName + "'";

        if (Violations.Count == 0)
            return title + " satisfied";

        string outcome = IsSatisfied
            ? Warnings.Any() ? " satisfied with warnings:" : " satisfied with notices:"
            : " not satisfied:";

        return title + outcome
            + string.Concat(Violations.Select(static v => Environment.NewLine + "  - " + v));
    }
}
