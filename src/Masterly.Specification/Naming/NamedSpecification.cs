namespace Masterly.Specification;

/// <summary>
/// Attaches a business name, a failure message and an error code to a specification.
/// The metadata travels with the specification through composition and shows up in traces,
/// trees, diagrams and policy violations. It does not change what the specification matches.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class NamedSpecification<T> : Specification<T>, IExpressionOperator<T>
{
    private readonly bool _evaluatesOperands;

    /// <summary>
    /// Attaches a business name, a failure message and an error code to a specification, without changing what it matches.
    /// </summary>
    public NamedSpecification(ISpecification<T> specification, string? name, string? message = null, string? code = null)
    {
        Inner = specification ?? throw new ArgumentNullException(nameof(specification));
        Name = name;
        Message = message;
        Code = code;
        _evaluatesOperands = LibrarySpecification.EvaluatesOperandsOf(this);
    }

    /// <summary>
    /// Gets the decorated specification.
    /// </summary>
    public ISpecification<T> Inner { get; }

    /// <summary>
    /// Gets the business name, for example "Adult".
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Gets the message reported when the specification is not satisfied.
    /// </summary>
    public string? Message { get; }

    /// <summary>
    /// Gets the machine-readable code reported when the specification is not satisfied.
    /// </summary>
    public string? Code { get; }

    public override bool IsSatisfiedBy(T obj)
    {
        // A subclass that overrides ToExpression() alone is evaluated as that says.
        if (!_evaluatesOperands)
            return base.IsSatisfiedBy(obj);

        return Inner.IsSatisfiedBy(obj);
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        return OperatorExpressionBuilder.Build(this);
    }

    SpecificationNodeKind ISpecificationOperator<T>.Kind => SpecificationNodeKind.Group;

    IReadOnlyList<ISpecification<T>> ISpecificationOperator<T>.Operands => [Inner];

    Expression<Func<T, bool>> IExpressionOperator<T>.Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst)
    {
        return operands[0];
    }

    public override string ToString()
    {
        // The inherited object.ToString() returns the type name, never null, despite its nullable annotation.
        return Name ?? Message ?? Code ?? base.ToString()!;
    }
}
