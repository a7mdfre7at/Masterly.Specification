namespace Masterly.Specification;

/// <summary>
/// Entry point for building policies.
/// </summary>
public static class Policy
{
    /// <summary>
    /// Starts a policy for <typeparamref name="T"/>.
    /// </summary>
    public static Policy<T> For<T>(string? name = null)
    {
        return new Policy<T>(name);
    }
}

/// <summary>
/// A named set of rules that reports every rule an object breaks, not just whether it passes.
/// Each rule is an ordinary specification, so the same rules can also filter a query.
/// </summary>
/// <typeparam name="T">The type of the object the policy applies to.</typeparam>
public sealed class Policy<T>(string? name = null)
{
    private readonly List<PolicyRule<T>> _rules = [];

    /// <summary>
    /// Gets the name of the policy.
    /// </summary>
    public string? Name { get; } = name;

    /// <summary>
    /// Gets the rules in the order they were added.
    /// </summary>
    public IReadOnlyList<PolicyRule<T>> Rules => _rules;

    /// <summary>
    /// Adds a rule the object must satisfy.
    /// </summary>
    public Policy<T> Require(ISpecification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Error, false);
    }

    /// <summary>
    /// Adds a rule the object must satisfy.
    /// </summary>
    public Policy<T> Require(Expression<Func<T, bool>> predicate, string? message = null, string? code = null)
    {
        return Add(new ExpressionSpecification<T>(predicate), message, code, RuleSeverity.Error, false);
    }

    /// <summary>
    /// Adds a rule the object must satisfy.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public Policy<T> Require(Specification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Error, false);
    }

    /// <summary>
    /// Adds a rule the object must not satisfy.
    /// </summary>
    public Policy<T> Forbid(ISpecification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Error, true);
    }

    /// <summary>
    /// Adds a rule the object must not satisfy.
    /// </summary>
    public Policy<T> Forbid(Expression<Func<T, bool>> predicate, string? message = null, string? code = null)
    {
        return Add(new ExpressionSpecification<T>(predicate), message, code, RuleSeverity.Error, true);
    }

    /// <summary>
    /// Adds a rule the object must not satisfy.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public Policy<T> Forbid(Specification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Error, true);
    }

    /// <summary>
    /// Adds a rule that is reported when not met but does not make the object fail the policy.
    /// </summary>
    public Policy<T> Warn(ISpecification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Warning, false);
    }

    /// <summary>
    /// Adds a rule that is reported when not met but does not make the object fail the policy.
    /// </summary>
    public Policy<T> Warn(Expression<Func<T, bool>> predicate, string? message = null, string? code = null)
    {
        return Add(new ExpressionSpecification<T>(predicate), message, code, RuleSeverity.Warning, false);
    }

    /// <summary>
    /// Adds a rule that is reported when not met but does not make the object fail the policy.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public Policy<T> Warn(Specification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Warning, false);
    }

    /// <summary>
    /// Adds an informational rule: it is reported with <see cref="RuleSeverity.Info"/> when not met,
    /// and never makes the object fail the policy.
    /// </summary>
    public Policy<T> Inform(ISpecification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Info, false);
    }

    /// <summary>
    /// Adds an informational rule: it is reported with <see cref="RuleSeverity.Info"/> when not met,
    /// and never makes the object fail the policy.
    /// </summary>
    public Policy<T> Inform(Expression<Func<T, bool>> predicate, string? message = null, string? code = null)
    {
        return Add(new ExpressionSpecification<T>(predicate), message, code, RuleSeverity.Info, false);
    }

    /// <summary>
    /// Adds an informational rule: it is reported with <see cref="RuleSeverity.Info"/> when not met,
    /// and never makes the object fail the policy.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public Policy<T> Inform(Specification<T> specification, string? message = null, string? code = null)
    {
        return Add(specification, message, code, RuleSeverity.Info, false);
    }

    /// <summary>
    /// Adds rules that only apply to objects satisfying <paramref name="condition"/>.
    /// </summary>
    public Policy<T> When(ISpecification<T> condition, Action<Policy<T>> rules)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(rules);

        Policy<T> scoped = new();
        rules(scoped);

        foreach (PolicyRule<T> rule in scoped._rules)
            _rules.Add(new PolicyRule<T>(condition.Implies(rule.Specification), rule.Name, rule.Code, rule.Message, rule.Severity));

        return this;
    }

    /// <summary>
    /// Adds rules that only apply to objects satisfying <paramref name="condition"/>.
    /// </summary>
    public Policy<T> When(Expression<Func<T, bool>> condition, Action<Policy<T>> rules)
    {
        return When((ISpecification<T>)new ExpressionSpecification<T>(condition), rules);
    }

    /// <summary>
    /// Adds rules that only apply to objects satisfying <paramref name="condition"/>.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public Policy<T> When(Specification<T> condition, Action<Policy<T>> rules)
    {
        return When((ISpecification<T>)condition, rules);
    }

    /// <summary>
    /// Adds every rule of another policy.
    /// </summary>
    public Policy<T> Include(Policy<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        _rules.AddRange(other._rules);
        return this;
    }

    /// <summary>
    /// Checks the object against every rule and reports all the rules it breaks.
    /// </summary>
    public PolicyResult Evaluate(T obj)
    {
        List<PolicyViolation> violations = [];

        foreach (PolicyRule<T> rule in _rules)
        {
            if (!rule.Specification.IsSatisfiedBy(obj))
                violations.Add(new PolicyViolation(rule.Name, rule.Code, rule.Message, rule.Severity));
        }

        return new PolicyResult(Name, violations);
    }

    /// <summary>
    /// Determines whether the object meets every rule of <see cref="RuleSeverity.Error"/> severity.
    /// </summary>
    public bool IsSatisfiedBy(T obj)
    {
        foreach (PolicyRule<T> rule in _rules)
        {
            if (rule.Severity == RuleSeverity.Error && !rule.Specification.IsSatisfiedBy(obj))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Throws when the object breaks a rule of <see cref="RuleSeverity.Error"/> severity.
    /// </summary>
    /// <exception cref="PolicyViolationException">The object does not satisfy the policy.</exception>
    public void EnsureSatisfiedBy(T obj)
    {
        Evaluate(obj).ThrowIfFailed();
    }

    /// <summary>
    /// Returns a single specification that is satisfied exactly when the policy is, so the policy can be
    /// used to filter a query. Warnings and informational rules do not take part.
    /// </summary>
    public ISpecification<T> ToSpecification()
    {
        List<ISpecification<T>> required = _rules
            .Where(static r => r.Severity == RuleSeverity.Error)
            .Select(static r => r.Specification)
            .ToList();

        return required.Count == 0 ? new AnySpecification<T>() : new AllSpecification<T>(required);
    }

    private Policy<T> Add(ISpecification<T> specification, string? message, string? code, RuleSeverity severity, bool forbid)
    {
        ArgumentNullException.ThrowIfNull(specification);

        NamedSpecification<T>? named = specification as NamedSpecification<T>;
        string? ruleName = named?.Name;
        string label = ruleName ?? specification.Describe();

        string resolvedMessage = message
            ?? named?.Message
            ?? (forbid ? label + " must not be satisfied" : label + " was not satisfied");

        _rules.Add(new PolicyRule<T>(
            forbid ? specification.Not() : specification,
            ruleName,
            code ?? named?.Code,
            resolvedMessage,
            severity));

        return this;
    }
}
